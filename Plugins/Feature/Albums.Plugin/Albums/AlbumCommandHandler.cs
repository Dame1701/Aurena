// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Albums.Plugin.Artwork;
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Events;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Search;
using Albums.Plugin.Tools.MergeAlbum;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Albums;

// The album mutation-handler bodies, moved out of AlbumMediaLibrary so the coordinator stays a thin
// lifecycle + scan-consumer + index-rebuild hub and these write paths are unit-testable. This is a
// plain collaborator: it MUST NOT subscribe to the bus. AlbumMediaLibrary is the single album
// subscriber on purpose (its serial queue is the concurrency guard for the shared album DB + cache),
// so all Subscribe/SubscribeAsync wiring stays there and delegates each body to this class. The bus
// is injected for publishing results only, never for subscribing.
internal sealed class AlbumCommandHandler
{
    private readonly IArtworkService _artworkService;
    private readonly AlbumCache _cache;
    private readonly ILogger<AlbumCommandHandler> _logger;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly ITrackScanService _scanner;
    private readonly ISearchService _searchService;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly IAlbumTagWriter _tagWriter;

    public AlbumCommandHandler(
        IServiceScopeFactory serviceScopeFactory,
        IMemoryMessageBus messageBus,
        IArtworkService artworkService,
        ISearchService searchService,
        ITrackScanService scanner,
        IAlbumTagWriter tagWriter,
        IMediaPoolService mediaPoolService,
        AlbumCache cache,
        ILogger<AlbumCommandHandler> logger)
    {
        _serviceScopeFactory = serviceScopeFactory;
        _messageBus = messageBus;
        _artworkService = artworkService;
        _searchService = searchService;
        _scanner = scanner;
        _tagWriter = tagWriter;
        _mediaPoolService = mediaPoolService;
        _cache = cache;
        _logger = logger;
    }

    public void OnAlbumAdded(AlbumAddedEvent e)
    {
        _cache.Cache(e.Album);
    }

    public void OnAlbumUpdated(AlbumUpdatedEvent e)
    {
        _cache.Cache(e.Album);
        AlbumSearchIndexing.Index(_searchService, [e.Album]);
    }

    // Reconciles a produced album (CD rip, import) against what actually landed on disk, then indexes it and
    // fetches its artwork. Deliberately NOT keyed on the scan's "newly added" list: a producing workflow claims
    // the album row up front as its anti-duplicate claim (§9.3), so the scan finds an existing album and adds
    // nothing — which would silently skip both steps and leave the album unsearchable and coverless.
    public async Task OnAlbumRipCompletedAsync(AlbumRipCompletedEvent e)
    {
        await ScanDirectoryIntoLibraryAsync(e.PoolId, e.OutputDirectory);

        if (_mediaPoolService.GetById(e.PoolId) is not { } pool)
        {
            return;
        }

        var album = await WithRepositoryAsync((repo, _) =>
            repo.FindAlbumByLocationAsync(e.PoolId, pool.ToRelative(e.OutputDirectory)));
        if (album is null)
        {
            _logger.LogWarning("Rip completed: no album at '{Directory}' to finalise", e.OutputDirectory);
            return;
        }

        AlbumSearchIndexing.Index(_searchService, [Models.AlbumSnapshot.From(album)]);
        await _artworkService.GetArtwork(album);
    }

    public async Task OnAlbumMergeCompletedAsync(AlbumMergeCompletedEvent e)
    {
        var newAlbums = await ScanDirectoryIntoLibraryAsync(e.PoolId, e.OutputDirectory);
        if (newAlbums.Count == 0)
        {
            return;
        }

        var finalAlbum = newAlbums[0];
        AlbumSearchIndexing.Index(_searchService, [Models.AlbumSnapshot.From(finalAlbum)]);

        await _artworkService.GetArtwork(finalAlbum);

        _messageBus.PublishOpenCollection(finalAlbum);
    }

    public async Task SaveTagsAsync(SaveTrackTagsRequestedEvent e)
    {
        await WithRepositoryAsync((repo, unitOfWork) => _tagWriter.SaveTagsAsync(e, repo, unitOfWork));
    }

    // Runs inline (not Task.Run): the bus serialises this on the album subscriber's queue alongside the
    // rip/merge/tag/scan mutations that share this DB and cache, so they never overlap and race. The
    // publisher already returns immediately (Publish is non-blocking), so inline costs the caller nothing.
    public async Task RescanAlbumAsync(RescanAlbumRequestEvent e)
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
        AlbumSearchIndexing.Index(_searchService, newAlbums.Select(Models.AlbumSnapshot.From));

        var removedIds = await albumRepository.RemoveStaleTracksAsync(albumToRescan.Id, currentRelativePaths);
        await unitOfWork.SaveChangesAsync();
        if (removedIds.Count > 0)
        {
            _searchService.RemoveTracksFromSearchIndex(removedIds);
            _messageBus.Publish(new TracksRemovedEvent(removedIds.ToImmutableArray()));
        }

        // Always announce completion — even a rescan that changed nothing publishes this so the tile /
        // header can flash the artwork as an acknowledgement (the AlbumUpdated/TracksRemoved events above
        // fire only when something actually changed, so they can't confirm a no-op ran).
        _messageBus.Publish(new AlbumRescanCompletedEvent(albumToRescan.Id));
    }

    // Runs inline (not Task.Run): see RescanAlbumAsync — the bus's serial queue is the concurrency guard
    // for the shared album DB and cache, and the publisher never blocks on us.
    public async Task DeleteAlbumAsync(DeleteAlbumRequestEvent e)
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
        _searchService.RemoveAlbumsFromSearchIndex(albumToDelete.Id);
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