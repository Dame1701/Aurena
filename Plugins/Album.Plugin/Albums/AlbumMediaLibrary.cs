// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using IconPacks.Avalonia.PhosphorIcons;
using Models = Album.Plugin.Data.Models;
using TrackSearchResult = Album.Plugin.Search.TrackSearchResult;

namespace Album.Plugin.Albums;

internal sealed class AlbumMediaLibrary : IHostedService, ISearchIndexRebuilder, IMediaScanConsumer
{
    // Albums stream into the grid in batches; each batch is one UI-thread post + one ItemsRepeater
    // update, so a tiny batch means thousands of posts at large library sizes. Kept large enough to
    // slash that churn, small enough that the transient per-batch track set (cleared in FlushBatch)
    // stays negligible.
    private const int BatchRetrieveCount = 250;
    private readonly IArtworkService _artworkService;
    private readonly ILogger<AlbumMediaLibrary> _logger;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IPendingDeletesService _pendingDeletes;
    private readonly Lock _scanLock = new();
    private readonly ITrackScanService _scanner;
    private readonly ISearchService _searchService;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly IAlbumTagWriter _tagWriter;
    private volatile bool _isRebuilding;
    private volatile SortPreferences _sortPreferences;
    private volatile ScannerState _state = ScannerState.Idle;

    // Per-scan session state, held between BeginScanAsync and CompleteScanAsync. The scan coordinator
    // runs one scan at a time, so a single set of fields is safe (no concurrent scans).
    private IServiceScope? _scanScope;
    private IAlbumRepository? _scanRepository;
    private IUnitOfWork<AlbumContext>? _scanUnitOfWork;
    private List<Models.Album> _scanNewAlbums = [];
    private List<string> _scanErrors = [];
    private int _scanItemsChanged;
    private bool _scanSkipped;

    // The pools whose root exists on disk this scan — the only pools in scope for orphan pruning, so an
    // unmounted/inaccessible pool is never mistaken for "all its albums were deleted".
    private List<MediaPool> _scanPools = [];

    public AlbumMediaLibrary(
        IServiceScopeFactory serviceScopeFactory,
        IMemoryMessageBus messageBus,
        IArtworkService artworkService,
        ISearchService searchService,
        ITrackScanService scanner,
        IAlbumTagWriter tagWriter,
        IPendingDeletesService pendingDeletes,
        IMediaPoolService mediaPoolService,
        IConfiguration configuration,
        ILogger<AlbumMediaLibrary> logger)
    {
        _logger = logger;
        _serviceScopeFactory = serviceScopeFactory;
        _sortPreferences = new SortPreferences(
            AlbumSortKey.ParseMode(configuration["Album.Plugin:SortMode"]),
            bool.TryParse(configuration["Album.Plugin:SortDescending"], out var descending) && descending);
        _artworkService = artworkService;
        _searchService = searchService;
        _scanner = scanner;
        _tagWriter = tagWriter;
        _pendingDeletes = pendingDeletes;
        _mediaPoolService = mediaPoolService;

        _messageBus = messageBus;
        _messageBus.SubscribeAsync<MediaLibraryRequestItemsEvent>(RequestItemsAsync);
        _messageBus.SubscribeAsync<MediaLibrarySearchItemsEvent>(SearchItemsAsync);

        _messageBus.Subscribe<RescanAlbumRequestEvent>(RescanAlbum);
        _messageBus.Subscribe<DeleteAlbumRequestEvent>(DeleteAlbum);
        _messageBus.SubscribeAsync<AlbumRipCompletedEvent>(OnAlbumRipCompletedAsync);
        _messageBus.SubscribeAsync<AlbumMergeCompletedEvent>(OnAlbumMergeCompletedAsync);
        _messageBus.SubscribeAsync<SaveTrackTagsRequestedEvent>(SaveTagsAsync);
        _messageBus.Subscribe<AlbumAddedEvent>(OnAlbumAdded);
        _messageBus.Subscribe<AlbumUpdatedEvent>(OnAlbumUpdated);
        _messageBus.Subscribe<AlbumSortChangedEvent>(OnSortChanged);
    }

    public MediaLibraryId Id => MediaLibraryIds.AlbumMediaLibraryId;

    private ConcurrentDictionary<AlbumId, Models.Album> Albums { get; } = new();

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
                IndexAlbums(albums);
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

    public async Task BeginScanAsync(CancellationToken ct)
    {
        lock (_scanLock)
        {
            // A search-index rebuild owns the index; skip this scan rather than corrupt it. The
            // coordinator still calls Consume/Complete, which no-op while skipped.
            _scanSkipped = _isRebuilding;
            if (!_scanSkipped)
            {
                State = ScannerState.ScanningMusic;
            }
        }

        if (_scanSkipped)
        {
            return;
        }

        _scanScope = _serviceScopeFactory.CreateScope();
        _scanRepository = _scanScope.ServiceProvider.GetRequiredService<IAlbumRepository>();
        _scanUnitOfWork = _scanScope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>();
        _scanNewAlbums = [];
        _scanErrors = [];
        _scanItemsChanged = 0;
        _scanPools = (await _mediaPoolService.GetAllAsync())
            .Where(p => Directory.Exists(p.RootPath))
            .ToList();
    }

    public async Task ConsumeAsync(ScanUnit unit, IProgress<int> progress, CancellationToken ct)
    {
        if (_scanSkipped || _scanRepository is null || _scanUnitOfWork is null)
        {
            return;
        }

        // Tick the hub's progress per file, and surface each added/updated album to the right pool
        // tab; itemsChanged tallies them so completion can gate the artwork sweep.
        var reporter = new ScanProgressReporter(
            () => progress.Report(1),
            (album, status) =>
            {
                _scanItemsChanged++;
                _messageBus.Publish(new MediaScanItemFoundEvent(
                    Id, album.MediaPoolId, album.Name, album.Artist, album.DirectoryPath, status));
            });

        await _scanner.ScanDirectoryFilesAsync(
            _scanRepository, _scanUnitOfWork, unit.Pool, unit.Directory, unit.Files,
            _scanNewAlbums, _scanErrors, reporter, ct);
    }

    public async Task CompleteScanAsync(CancellationToken ct)
    {
        if (_scanSkipped)
        {
            _scanSkipped = false;
            return;
        }

        try
        {
            // Prune albums/tracks no longer on disk. Only on a full, non-cancelled run — a cancelled
            // scan never visited every directory, so pruning then would delete things it simply hadn't
            // reached yet.
            if (!ct.IsCancellationRequested)
            {
                await PruneOrphansAsync();
            }

            _logger.LogInformation("Album scan completed — {AlbumCount} new album(s) added", _scanNewAlbums.Count);
            IndexAlbums(_scanNewAlbums);

            // ItemsChanged gates post-scan work (the artwork sweep) and errors ride along so the hub
            // can surface them.
            _messageBus.Publish(new MediaLibraryScanCompletedEvent(Id, _scanItemsChanged, [.. _scanErrors]));
        }
        finally
        {
            _scanScope?.Dispose();
            _scanScope = null;
            _scanRepository = null;
            _scanUnitOfWork = null;
            _scanNewAlbums = [];
            _scanErrors = [];
            _scanPools = [];
            State = ScannerState.Idle;
        }
    }

    // Reconciles the database against disk after a full scan: any track whose file is gone is removed,
    // and an album left with no tracks (its folder deleted or emptied) is removed entirely. Scoped to
    // pools whose root exists, so an unmounted pool can never be read as "everything deleted". Per-track
    // existence (not per-directory) keeps multi-disc albums safe when only one disc is removed.
    private async Task PruneOrphansAsync()
    {
        if (_scanRepository is null || _scanUnitOfWork is null || _scanPools.Count == 0)
        {
            return;
        }

        var poolsById = _scanPools.ToDictionary(p => p.Id);

        // Read-only pass first: decide what to prune without issuing writes while the stream's reader is
        // still open (one active reader per SQLite connection).
        var albumsToDelete = new List<Models.Album>();
        var staleByAlbum = new List<(AlbumId AlbumId, HashSet<string> Keep)>();

        await foreach (var album in _scanRepository.GetAllAlbumsWithTracksAsyncEnumerable())
        {
            if (!poolsById.TryGetValue(album.MediaPoolId, out var pool))
            {
                // Pool not in scope this scan (unmounted, or removed from config) — leave it untouched.
                continue;
            }

            var keep = album.Tracks
                .Where(t => File.Exists(pool.ToAbsolute(t.FilePath)))
                .Select(t => t.FilePath)
                .ToHashSet();

            if (keep.Count == album.Tracks.Count)
            {
                continue;
            }

            if (keep.Count == 0)
            {
                albumsToDelete.Add(album);
            }
            else
            {
                staleByAlbum.Add((album.Id, keep));
            }
        }

        if (albumsToDelete.Count == 0 && staleByAlbum.Count == 0)
        {
            return;
        }

        var removedTrackIds = new List<TrackId>();
        foreach (var album in albumsToDelete)
        {
            removedTrackIds.AddRange(await _scanRepository.DeleteAlbumAsync(album.Id));
        }

        foreach (var (albumId, keep) in staleByAlbum)
        {
            removedTrackIds.AddRange(await _scanRepository.RemoveStaleTracksAsync(albumId, keep));
        }

        await _scanUnitOfWork.SaveChangesAsync(CancellationToken.None);

        // Keep the in-memory cache, search index and grid in step with the prune.
        if (albumsToDelete.Count > 0)
        {
            _searchService.RemoveAlbumsFromSearchIndex(albumsToDelete);
            foreach (var album in albumsToDelete)
            {
                Albums.TryRemove(album.Id, out _);
                _messageBus.Publish(new AlbumRemovedEvent(album.Id));
            }
        }

        if (removedTrackIds.Count > 0)
        {
            _searchService.RemoveTracksFromSearchIndex(removedTrackIds);
            _messageBus.Publish(new TracksRemovedEvent(removedTrackIds.ToImmutableArray()));
        }

        _logger.LogInformation(
            "Album scan pruned {AlbumCount} removed album(s) and {TrackCount} orphaned track(s)",
            albumsToDelete.Count, removedTrackIds.Count);
    }

    private async Task RequestItemsAsync(MediaLibraryRequestItemsEvent e)
    {
        if (e.Id != Id)
        {
            return;
        }

        State = ScannerState.LoadingAlbumsFromDb;

        var counter = 0;
        var retrievedBatch = new List<Models.Album>();
        var firstBatch = true;

        var (mode, descending) = ReadSortPreferences();

        try
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var albumRepository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>();

            await albumRepository.BackfillSortKeysAsync();
            await unitOfWork.SaveChangesAsync();

            var pools = (await _mediaPoolService.GetAllAsync())
                .ToDictionary(p => p.Id);

            // The search index is already built (BuildIndexAsync runs first, in StartAsync), so the
            // grid load only ever streams track-less summaries — no indexing happens here.
            await foreach (var album in albumRepository.GetAllAlbumSummariesAsyncEnumerable(mode, descending))
            {
                AttachPool(album, pools);

                if (counter > 0 && counter % BatchRetrieveCount == 0)
                {
                    FlushBatch(retrievedBatch, firstBatch);
                    firstBatch = false;

                    counter = 0;
                    retrievedBatch = [];
                }

                retrievedBatch.Add(album);
                counter++;
            }

            if (retrievedBatch.Count > 0)
            {
                FlushBatch(retrievedBatch, firstBatch);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to scan album media library");
        }

        State = ScannerState.Idle;
    }

    // Caches the summaries and streams them into the grid. The stream is already track-less
    // (GetAllAlbumSummariesAsyncEnumerable) and the index is built separately, so there is nothing
    // to index or clear here.
    private void FlushBatch(List<Models.Album> batch, bool isInitialBatch)
    {
        AddAlbums(batch);
        _messageBus.Publish(new AlbumsAddedEvent(batch, true, isInitialBatch));
    }


    // Seeded from config at startup, then kept current by OnSortChanged so empty-search ordering never
    // depends on appsettings.json reload timing (which lags the in-VM sort change by the file watcher).
    private (AlbumSortMode Mode, bool Descending) ReadSortPreferences()
    {
        var prefs = _sortPreferences;
        return (prefs.Mode, prefs.Descending);
    }

    private void OnSortChanged(AlbumSortChangedEvent e)
    {
        _sortPreferences = new SortPreferences(AlbumSortKey.ParseMode(e.SortMode), e.SortDescending);
    }

    private async Task SearchItemsAsync(MediaLibrarySearchItemsEvent e)
    {
        if (e.Id != Id)
        {
            return;
        }

        if (string.IsNullOrEmpty(e.SearchTerms))
        {
            var (mode, descending) = ReadSortPreferences();
            var ordered = AlbumSortKey.Order(Albums.Values, mode, descending).ToList();
            _messageBus.Publish(new AlbumsAddedEvent(ordered, true, true));
            return;
        }

        var albumIds = _searchService.SearchAlbums(e.SearchTerms);
        var albumResults = new List<Models.Album>();
        foreach (var albumId in albumIds)
        {
            if (Albums.TryGetValue(albumId, out var value))
            {
                albumResults.Add(value);
            }
        }

        _messageBus.Publish(new AlbumSearchResultsEvent(albumResults));

        // Tracks are no longer resident, so the matched track rows are fetched from the DB (bounded
        // by result count) and paired with their already-resident album summaries.
        var trackPairs = _searchService.SearchTracks(e.SearchTerms).ToList();
        var trackResults = new List<TrackSearchResult>(trackPairs.Count);

        if (trackPairs.Count > 0)
        {
            var tracks = await WithRepositoryAsync((repo, _) =>
                repo.GetTracksByIdsAsync(trackPairs.Select(p => p.Item1).ToList()));
            var trackById = tracks.ToDictionary(t => t.Id);

            foreach (var (trackId, albumId) in trackPairs)
            {
                if (Albums.TryGetValue(albumId, out var album) && trackById.TryGetValue(trackId, out var track))
                {
                    trackResults.Add(new TrackSearchResult(track, album));
                }
            }
        }

        _messageBus.Publish(new TrackSearchResultsEvent(trackResults));
    }

    private async Task OnAlbumRipCompletedAsync(AlbumRipCompletedEvent e)
    {
        var newAlbums = await ScanDirectoryIntoLibraryAsync(e.PoolId, e.OutputDirectory);
        IndexAlbums(newAlbums);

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
        IndexAlbums(finalAlbum);

        await _artworkService.GetArtwork(finalAlbum);

        _messageBus.Publish(new OpenCollectionEvent(finalAlbum));
    }

    private void OnAlbumAdded(AlbumAddedEvent e)
    {
        CacheAlbum(e.Album);
    }

    private void OnAlbumUpdated(AlbumUpdatedEvent e)
    {
        CacheAlbum(e.Album);
        IndexAlbums(e.Album);
    }

    private async Task SaveTagsAsync(SaveTrackTagsRequestedEvent e)
    {
        await WithRepositoryAsync((repo, unitOfWork) => _tagWriter.SaveTagsAsync(e, repo, unitOfWork));
    }

    private void RescanAlbum(RescanAlbumRequestEvent e)
    {
        if (!Albums.TryGetValue(e.Id, out var albumToRescan))
        {
            _logger.LogWarning("RescanAlbum: album {Id} not found in cache", e.Id);
            return;
        }

        Task.Run(async () =>
        {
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
            IndexAlbums(newAlbums);

            var removedIds = await albumRepository.RemoveStaleTracksAsync(albumToRescan.Id, currentRelativePaths);
            await unitOfWork.SaveChangesAsync();
            if (removedIds.Count > 0)
            {
                _searchService.RemoveTracksFromSearchIndex(removedIds);
                _messageBus.Publish(new TracksRemovedEvent(removedIds.ToImmutableArray()));
            }
        });
    }

    private void DeleteAlbum(DeleteAlbumRequestEvent e)
    {
        if (!Albums.TryGetValue(e.Id, out var albumToDelete))
        {
            _logger.LogWarning("DeleteAlbum: album {Id} not found in cache", e.Id);
            return;
        }

        Task.Run(async () =>
        {
            // DB-first: removing the library entry is the atomic step. If the optional file
            // delete then fails we are left with orphaned files (harmless, recoverable) rather
            // than a ghost album row pointing at missing files.
            var removedTrackIds = await WithRepositoryAsync(async (repo, unitOfWork) =>
            {
                var ids = await repo.DeleteAlbumAsync(albumToDelete.Id);
                await unitOfWork.SaveChangesAsync();
                return ids;
            });
            Albums.TryRemove(e.Id, out _);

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
        });
    }

    // Track FilePaths stay pool-relative; only attach the pool reference so consumers can
    // resolve to absolute on demand via IMediaPoolService.
    private static void AttachPool(Models.Album album, Dictionary<MediaPoolId, MediaPool> pools)
    {
        if (pools.TryGetValue(album.MediaPoolId, out var albumPool))
        {
            album.MediaPool = albumPool;
        }
    }

    private void LogScanErrors(IReadOnlyCollection<string> errors, string context)
    {
        if (errors.Count > 0)
        {
            _logger.LogWarning("Scan of '{Context}' completed with {ErrorCount} error(s)", context, errors.Count);
        }
    }

    private void AddAlbums(params IEnumerable<Models.Album> albums)
    {
        foreach (var album in albums)
        {
            Albums.TryAdd(album.Id, album);
        }
    }

    // The live in-memory working set that backs the grid, search hydration, and per-album actions.
    // MediaPool is reattached from the stored MediaPoolId so the entry stays resolvable regardless
    // of whether the event publisher set it.
    private void CacheAlbum(Models.Album album)
    {
        album.MediaPool ??= _mediaPoolService.GetById(album.MediaPoolId);
        Albums[album.Id] = album;
    }

    private void IndexAlbums(params IEnumerable<Models.Album> albums)
    {
        var list = albums.ToList();

        // Tracks are committed before the album doc so the album doc serves as a "fully indexed"
        // marker. BuildIndexAsync's resume skips an album only when its doc is present (GetIndexedAlbumIds),
        // and these are two separate Lucene commits — so a crash between them must leave the album
        // ABSENT, not present-with-missing-tracks. Indexing tracks first guarantees that: the worst a
        // crash leaves is tracks-without-album, which the resume re-indexes in full next launch.
        _searchService.AddTracksToSearchIndex(list.SelectMany(a => a.Tracks.Select(t => (t, a))));
        _searchService.AddAlbumsToSearchIndex(list);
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

    private sealed record SortPreferences(AlbumSortMode Mode, bool Descending);
}