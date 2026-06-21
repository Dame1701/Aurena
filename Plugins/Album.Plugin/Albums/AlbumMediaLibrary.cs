// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using Album.Plugin.Artwork;
using Album.Plugin.Data;
using Album.Plugin.Data.Repository;
using Album.Plugin.Events;
using Album.Plugin.MediaScan;
using Album.Plugin.Search;
using Album.Plugin.Tools.MergeAlbum;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Services;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.UI;
using Aurena.UI.Icons;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using IconPacks.Avalonia.PhosphorIcons;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Albums;

internal sealed class AlbumMediaLibrary : IHostedService, ISearchIndexRebuilder, IMediaScanConsumer
{
    private readonly IArtworkService _artworkService;
    private readonly AlbumCache _cache;
    private readonly ILogger<AlbumMediaLibrary> _logger;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IPendingDeletesService _pendingDeletes;
    private readonly AlbumLibraryQueryService _queryService;
    private readonly Lock _scanLock = new();
    private readonly ITrackScanService _scanner;
    private readonly ISearchService _searchService;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly IAlbumTagWriter _tagWriter;
    private volatile bool _isRebuilding;
    private volatile ScannerState _state = ScannerState.Idle;

    public AlbumMediaLibrary(
        IServiceScopeFactory serviceScopeFactory,
        IMemoryMessageBus messageBus,
        IArtworkService artworkService,
        ISearchService searchService,
        ITrackScanService scanner,
        IAlbumTagWriter tagWriter,
        IPendingDeletesService pendingDeletes,
        IMediaPoolService mediaPoolService,
        AlbumCache cache,
        AlbumLibraryQueryService queryService,
        ILogger<AlbumMediaLibrary> logger)
    {
        _logger = logger;
        _serviceScopeFactory = serviceScopeFactory;
        _artworkService = artworkService;
        _searchService = searchService;
        _scanner = scanner;
        _tagWriter = tagWriter;
        _pendingDeletes = pendingDeletes;
        _mediaPoolService = mediaPoolService;
        _cache = cache;
        _queryService = queryService;

        _messageBus = messageBus;
        _messageBus.SubscribeAsync<MediaLibraryRequestItemsEvent>(RequestItemsAsync);
        _messageBus.SubscribeAsync<MediaLibrarySearchItemsEvent>(SearchItemsAsync);

        _messageBus.SubscribeAsync<RescanAlbumRequestEvent>(RescanAlbumAsync);
        _messageBus.SubscribeAsync<DeleteAlbumRequestEvent>(DeleteAlbumAsync);
        _messageBus.SubscribeAsync<AlbumRipCompletedEvent>(OnAlbumRipCompletedAsync);
        _messageBus.SubscribeAsync<AlbumMergeCompletedEvent>(OnAlbumMergeCompletedAsync);
        _messageBus.SubscribeAsync<SaveTrackTagsRequestedEvent>(SaveTagsAsync);
        _messageBus.Subscribe<AlbumAddedEvent>(OnAlbumAdded);
        _messageBus.Subscribe<AlbumUpdatedEvent>(OnAlbumUpdated);
        _messageBus.Subscribe<AlbumSortChangedEvent>(OnSortChanged);
    }

    public MediaLibraryId Id => MediaLibraryIds.AlbumMediaLibraryId;

    public ScannerState State
    {
        get => _state;
        set => _state = value;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();
        await context.Database.MigrateAsync(cancellationToken);

        var albumRepository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>();
        await albumRepository.BackfillSortKeysAsync();
        await albumRepository.BackfillGenreIndexAsync();
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await _pendingDeletes.ProcessAsync();

        // Prime the media-pool cache so later synchronous path resolution never blocks.
        await _mediaPoolService.GetAllAsync();

        // Build the search index before the grid loads. This is awaited inside StartAsync so the
        // startup splash stays up (and shows progress) until it finishes; it's a fast no-op when the
        // persisted index is already current, and resumes mid-build after a crash.
        await BuildIndexAsync(albumRepository, cancellationToken);

        _messageBus.Publish(new MediaLibraryRequestItemsEvent(Id));
    }

    // Force a full re-index: wipe the persisted index, then run the same resumable build StartAsync
    // uses — which now finds every album absent and re-indexes it from the current database and current
    // indexing code. Skipped (not queued) if a scan or another rebuild is already running; the busy flag
    // also blocks a scan from starting mid-rebuild.
    public async Task RebuildAsync(CancellationToken cancellationToken)
    {
        lock (_scanLock)
        {
            if (State != ScannerState.Idle || _isRebuilding)
            {
                _logger.LogInformation("Search index rebuild skipped — library is busy");
                return;
            }

            _isRebuilding = true;
        }

        try
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var albumRepository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();

            _searchService.ClearIndex();
            await BuildIndexAsync(albumRepository, cancellationToken);
        }
        finally
        {
            lock (_scanLock)
            {
                _isRebuilding = false;
            }
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    // Brings the persisted search index in line with the database. Walks the album ids in chunks and
    // indexes only those not already present, so a crash or force-quit mid-build simply resumes next
    // launch (per-batch commits are durable, index writes are idempotent per AlbumId). Progress is
    // reported over the FULL album count from the first chunk — no slow whole-index scan up front —
    // so the splash shows a moving percentage immediately; an already-complete index flies through
    // (every chunk is a handful of fast term seeks) and reports 100% without re-indexing anything.
    private async Task BuildIndexAsync(IAlbumRepository albumRepository, CancellationToken cancellationToken)
    {
        // Immediate feedback before the album-id query so the splash never looks frozen on the
        // previous "Starting…" message. Total == 0 means "preparing".
        _messageBus.Publish(new LibraryIndexingProgressEvent(0, 0));

        var dbIds = await albumRepository.GetAllAlbumIdsAsync();
        if (dbIds.Count == 0)
        {
            return;
        }

        const int indexChunkSize = 500;
        var indexedCount = 0;
        var processed = 0;
        _messageBus.Publish(new LibraryIndexingProgressEvent(processed, dbIds.Count));

        foreach (var chunk in dbIds.Chunk(indexChunkSize))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var alreadyIndexed = _searchService.GetIndexedAlbumIds(chunk);
            var toIndex = chunk.Where(id => !alreadyIndexed.Contains(id)).ToList();

            if (toIndex.Count > 0)
            {
                var albums = await albumRepository.GetAlbumsByIdsWithTracksAsync(toIndex);
                AlbumSearchIndexing.Index(_searchService, albums);
                indexedCount += albums.Count;
            }

            processed += chunk.Length;
            _messageBus.Publish(new LibraryIndexingProgressEvent(processed, dbIds.Count));
        }

        if (indexedCount > 0)
        {
            _logger.LogInformation("Search index build complete — {Count} album(s) indexed", indexedCount);
        }
    }

    // --- IMediaScanConsumer ---
    // The album library is a ByDirectory consumer: the scan coordinator owns the single directory
    // walk across all plugins and hands this library each directory's audio files; the library scans
    // them into one album, commits, and reports each added/updated album back to the hub.

    public ScanMode Mode => ScanMode.ByDirectory;

    public IconDescriptor Icon => PackIconPhosphorIconsKind.VinylRecord;

    public string Label => "Albums";

    // Matches AlbumsPluginViewModel.PluginName so the Scan hub can order tallies by the tab order.
    public string PluginName => "Albums";

    public IReadOnlySet<string> FileExtensions => FileTypes.MusicExtensions;

    public async Task<IMediaScanSession> BeginScanAsync(CancellationToken ct)
    {
        bool skip;
        lock (_scanLock)
        {
            // A search-index rebuild owns the index; opt this scan out rather than corrupt it. The
            // coordinator still drives and disposes the returned session, which no-ops while skipped.
            skip = _isRebuilding;
            if (!skip)
            {
                State = ScannerState.ScanningMusic;
            }
        }

        if (skip)
        {
            return NoOpMediaScanSession.Instance;
        }

        try
        {
            return await AlbumScanSession.BeginAsync(
                _serviceScopeFactory, _scanner, _searchService, _messageBus, _mediaPoolService, _cache, _logger,
                onCompleted: () => State = ScannerState.Idle);
        }
        catch
        {
            // The session never came into existence, so the coordinator can't dispose it back to Idle —
            // unwind the state we just set ourselves.
            State = ScannerState.Idle;
            throw;
        }
    }

    // The grid-load and search bodies live in AlbumLibraryQueryService; the library keeps the
    // subscriptions and owns the scanner-state transitions around a load (LoadingAlbumsFromDb gates a
    // concurrent rebuild) so the read path itself stays state-free.
    private async Task RequestItemsAsync(MediaLibraryRequestItemsEvent e)
    {
        if (e.Id != Id)
        {
            return;
        }

        State = ScannerState.LoadingAlbumsFromDb;
        try
        {
            await _queryService.LoadAsync();
        }
        finally
        {
            State = ScannerState.Idle;
        }
    }

    private Task SearchItemsAsync(MediaLibrarySearchItemsEvent e)
    {
        return e.Id != Id ? Task.CompletedTask : _queryService.SearchAsync(e.SearchTerms);
    }

    private void OnSortChanged(AlbumSortChangedEvent e)
    {
        _queryService.UpdateSortPreferences(e.SortMode, e.SortDescending);
    }

    private async Task OnAlbumRipCompletedAsync(AlbumRipCompletedEvent e)
    {
        var newAlbums = await ScanDirectoryIntoLibraryAsync(e.PoolId, e.OutputDirectory);
        AlbumSearchIndexing.Index(_searchService, newAlbums);

        foreach (var newAlbum in newAlbums)
        {
            await _artworkService.GetArtwork(newAlbum);
        }
    }

    private async Task OnAlbumMergeCompletedAsync(AlbumMergeCompletedEvent e)
    {
        var newAlbums = await ScanDirectoryIntoLibraryAsync(e.PoolId, e.OutputDirectory);
        if (newAlbums.Count == 0)
        {
            return;
        }

        var finalAlbum = newAlbums[0];
        AlbumSearchIndexing.Index(_searchService, [finalAlbum]);

        await _artworkService.GetArtwork(finalAlbum);

        _messageBus.Publish(new OpenCollectionEvent(finalAlbum));
    }

    private void OnAlbumAdded(AlbumAddedEvent e)
    {
        _cache.Cache(e.Album);
    }

    private void OnAlbumUpdated(AlbumUpdatedEvent e)
    {
        _cache.Cache(e.Album);
        AlbumSearchIndexing.Index(_searchService, [e.Album]);
    }

    private async Task SaveTagsAsync(SaveTrackTagsRequestedEvent e)
    {
        await WithRepositoryAsync((repo, unitOfWork) => _tagWriter.SaveTagsAsync(e, repo, unitOfWork));
    }

    // Runs inline (not Task.Run): the bus serialises this on the album subscriber's queue alongside the
    // rip/merge/tag/scan mutations that share this DB and cache, so they never overlap and race. The
    // publisher already returns immediately (Publish is non-blocking), so inline costs the caller nothing.
    private async Task RescanAlbumAsync(RescanAlbumRequestEvent e)
    {
        if (!_cache.TryGet(e.Id, out var albumToRescan))
        {
            _logger.LogWarning("RescanAlbum: album {Id} not found in cache", e.Id);
            return;
        }

        using var scope = _serviceScopeFactory.CreateScope();
        var albumRepository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>();

        var pool = _mediaPoolService.GetById(albumToRescan.MediaPoolId);
        if (pool is null)
        {
            return;
        }

        // Resident albums are track-less, so reload the full album to discover its track
        // directories (a multi-disc album can span sub-directories under DirectoryPath).
        var fullAlbum = await albumRepository.GetAlbumByIdAsync(albumToRescan.Id);
        if (fullAlbum is null)
        {
            return;
        }

        var trackDirs = fullAlbum.Tracks
            .Select(t => pool.ToAbsolute(Path.GetDirectoryName(t.FilePath)!))
            .Distinct()
            .ToList();

        var currentRelativePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in trackDirs)
        {
            if (!Directory.Exists(dir))
            {
                continue;
            }

            foreach (var f in Directory.GetFiles(dir))
            {
                if (FileTypes.IsSupportedFile(f) && !FileTypes.IsArtworkFile(f))
                {
                    currentRelativePaths.Add(pool.ToRelative(f));
                }
            }
        }

        // Scan/add before pruning stale tracks so live tracks are never transiently missing
        // if the scan fails partway; the two sets are disjoint (gone vs present on disk).
        var newAlbums = new List<Models.Album>();
        var errors = new List<string>();
        foreach (var dir in trackDirs.Where(Directory.Exists))
        {
            await _scanner.ScanDirectoryAsync(albumRepository, unitOfWork, pool, dir, newAlbums, errors);
        }

        LogScanErrors(errors, albumToRescan.DirectoryPath);
        AlbumSearchIndexing.Index(_searchService, newAlbums);

        var removedIds = await albumRepository.RemoveStaleTracksAsync(albumToRescan.Id, currentRelativePaths);
        await unitOfWork.SaveChangesAsync();
        if (removedIds.Count > 0)
        {
            _searchService.RemoveTracksFromSearchIndex(removedIds);
            _messageBus.Publish(new TracksRemovedEvent(removedIds.ToImmutableArray()));
        }
    }

    // Runs inline (not Task.Run): see RescanAlbumAsync — the bus's serial queue is the concurrency guard
    // for the shared album DB and cache, and the publisher never blocks on us.
    private async Task DeleteAlbumAsync(DeleteAlbumRequestEvent e)
    {
        if (!_cache.TryGet(e.Id, out var albumToDelete))
        {
            _logger.LogWarning("DeleteAlbum: album {Id} not found in cache", e.Id);
            return;
        }

        // DB-first: removing the library entry is the atomic step. If the optional file
        // delete then fails we are left with orphaned files (harmless, recoverable) rather
        // than a ghost album row pointing at missing files.
        var removedTrackIds = await WithRepositoryAsync(async (repo, unitOfWork) =>
        {
            var ids = await repo.DeleteAlbumAsync(albumToDelete.Id);
            await unitOfWork.SaveChangesAsync();
            return ids;
        });
        _cache.Remove(e.Id);

        // Keep the persisted index in step with the delete; otherwise the stale album doc would
        // force a full re-index on the next launch (the album-count freshness check would fail).
        _searchService.RemoveAlbumsFromSearchIndex(albumToDelete);
        _searchService.RemoveTracksFromSearchIndex(removedTrackIds);

        _messageBus.Publish(new AlbumRemovedEvent(albumToDelete.Id));

        var albumDir = _mediaPoolService.Resolve(albumToDelete.MediaPoolId, albumToDelete.DirectoryPath);

        // Safety: only ever delete a fully-resolved absolute path. A relative path here
        // would mean resolution failed, and deleting it would target the process CWD.
        if (e.DeleteFiles && Path.IsPathRooted(albumDir) && Directory.Exists(albumDir))
        {
            try
            {
                Directory.Delete(albumDir, true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "DeleteAlbum: failed to delete directory '{Path}'", albumDir);
                _messageBus.Publish(new AlbumDeleteFailedEvent(albumToDelete.Id,
                    $"The album was removed from your library, but its files could not be deleted: {ex.Message}"));
            }
        }
    }

    private void LogScanErrors(IReadOnlyCollection<string> errors, string context)
    {
        if (errors.Count > 0)
        {
            _logger.LogWarning("Scan of '{Context}' completed with {ErrorCount} error(s)", context, errors.Count);
        }
    }

    // Scans a directory into the library via a freshly-scoped repository and returns the albums
    // discovered (empty if the pool no longer exists). Indexing and artwork are left to the caller —
    // they differ between the rip and merge flows.
    private async Task<List<Models.Album>> ScanDirectoryIntoLibraryAsync(MediaPoolId poolId, string directory)
    {
        var pool = _mediaPoolService.GetById(poolId);
        if (pool is null)
        {
            return [];
        }

        var newAlbums = new List<Models.Album>();
        var errors = new List<string>();
        await WithRepositoryAsync((repo, unitOfWork) =>
            _scanner.ScanDirectoryAsync(repo, unitOfWork, pool, directory, newAlbums, errors));
        LogScanErrors(errors, directory);
        return newAlbums;
    }

    // Single place that scopes an IAlbumRepository for one unit of work, mirroring the write-through
    // pattern in MediaPoolService. The repository (and its DbContext) never escape the action, so the
    // scope is safe to dispose the moment it completes.
    private async Task WithRepositoryAsync(Func<IAlbumRepository, IUnitOfWork<AlbumContext>, Task> action)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>();
        await action(repository, unitOfWork);
    }

    private async Task<T> WithRepositoryAsync<T>(Func<IAlbumRepository, IUnitOfWork<AlbumContext>, Task<T>> action)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>();
        return await action(repository, unitOfWork);
    }
}