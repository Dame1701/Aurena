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
using Aurena.UI.Common;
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
internal sealed class AlbumCommandHandler(IServiceScopeFactory serviceScopeFactory,
    IMemoryMessageBus messageBus,
    IArtworkService artworkService,
    ISearchService searchService,
    ITrackScanService scanner,
    IAlbumTagWriter tagWriter,
    IMediaPoolService mediaPoolService,
    IFolderContentRemover folderContentRemover,
    AlbumCache cache,
    ILogger<AlbumCommandHandler> logger)
{

    // Keep a whole-pool TracksRemovedEvent under SQLite's WHERE-IN parameter ceiling (see RemovePoolAsync).
    private const int TrackRemovalBatchSize = 500;

    public void OnAlbumAdded(AlbumAddedEvent e)
    {
        cache.Cache(e.Album);
    }

    public void OnAlbumUpdated(AlbumUpdatedEvent e)
    {
        cache.Cache(e.Album);
        AlbumSearchIndexing.Index(searchService, [e.Album]);
    }

    // Reconciles a produced album (CD rip, import) against what actually landed on disk, then indexes it and
    // fetches its artwork. Deliberately NOT keyed on the scan's "newly added" list: a producing workflow claims
    // the album row up front as its anti-duplicate claim (§9.3), so the scan finds an existing album and adds
    // nothing — which would silently skip both steps and leave the album unsearchable and coverless.
    public async Task OnAlbumRipCompletedAsync(AlbumRipCompletedEvent e)
    {
        await ScanDirectoryIntoLibraryAsync(e.PoolId, e.OutputDirectory);

        if (mediaPoolService.GetById(e.PoolId) is not { } pool)
        {
            return;
        }

        var album = await WithRepositoryAsync((repo, _) =>
            repo.FindAlbumByLocationAsync(e.PoolId, pool.ToRelative(e.OutputDirectory)));
        if (album is null)
        {
            logger.LogWarning("Rip completed: no album at '{Directory}' to finalise", e.OutputDirectory);
            return;
        }

        AlbumSearchIndexing.Index(searchService, [Models.AlbumSnapshot.From(album)]);
        await artworkService.GetArtwork(album);
    }

    public async Task OnAlbumMergeCompletedAsync(AlbumMergeCompletedEvent e)
    {
        var newAlbums = await ScanDirectoryIntoLibraryAsync(e.PoolId, e.OutputDirectory);
        if (newAlbums.Count == 0)
        {
            return;
        }

        var finalAlbum = newAlbums[0];
        AlbumSearchIndexing.Index(searchService, [Models.AlbumSnapshot.From(finalAlbum)]);

        await artworkService.GetArtwork(finalAlbum);

        messageBus.PublishOpenCollection(finalAlbum);
    }

    public async Task SaveTagsAsync(SaveTrackTagsRequestedEvent e)
    {
        await WithRepositoryAsync((repo, unitOfWork) => tagWriter.SaveTagsAsync(e, repo, unitOfWork));
    }

    // Runs inline (not Task.Run): the bus serialises this on the album subscriber's queue alongside the
    // rip/merge/tag/scan mutations that share this DB and cache, so they never overlap and race. The
    // publisher already returns immediately (Publish is non-blocking), so inline costs the caller nothing.
    public async Task RescanAlbumAsync(RescanAlbumRequestEvent e)
    {
        if (!cache.TryGet(e.Id, out var albumToRescan))
        {
            logger.LogWarning("RescanAlbum: album {Id} not found in cache", e.Id);
            return;
        }

        using var scope = serviceScopeFactory.CreateScope();
        var albumRepository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>();

        var pool = mediaPoolService.GetById(albumToRescan.MediaPoolId);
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

        // The album's own folder always, plus the folder each surviving track sits in — a multi-disc album
        // spans sub-directories under DirectoryPath, so the track folders are not redundant. Deriving the
        // list from the tracks *alone* left an album whose files had all been deleted, and which the previous
        // rescan had therefore pruned to nothing, with no folder left to walk: putting the files back and
        // rescanning did nothing at all, and the album could never recover.
        var trackDirs = fullAlbum.Tracks
            .Select(t => pool.ToAbsolute(Path.GetDirectoryName(t.FilePath)!))
            .Concat(string.IsNullOrWhiteSpace(albumToRescan.DirectoryPath)
                ? []
                : [pool.ToAbsolute(albumToRescan.DirectoryPath)])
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
            await scanner.ScanDirectoryAsync(albumRepository, unitOfWork, pool, dir, newAlbums, errors);
        }

        LogScanErrors(errors, albumToRescan.DirectoryPath);
        AlbumSearchIndexing.Index(searchService, newAlbums.Select(Models.AlbumSnapshot.From));

        var removedIds = await albumRepository.RemoveStaleTracksAsync(albumToRescan.Id, currentRelativePaths);
        await unitOfWork.SaveChangesAsync();
        if (removedIds.Count > 0)
        {
            searchService.RemoveTracksFromSearchIndex(removedIds);
            messageBus.Publish(new TracksRemovedEvent(removedIds.ToImmutableArray()));

            // TracksRemovedEvent carries track ids and no album, so nothing holding this album by identity —
            // the hydration cache, the open track list — learns from it that the album's track set shrank.
            // Both went on showing files that are no longer on disk until Aurena was restarted. The scanner
            // announces the additions half of a rescan with AlbumUpdatedEvent; the prune is the other half of
            // the same rescan and says so the same way.
            var pruned = await albumRepository.GetAlbumByIdAsync(albumToRescan.Id);
            if (pruned is not null)
            {
                pruned.MediaPool = pool;
                messageBus.Publish(new AlbumUpdatedEvent(Models.AlbumSnapshot.From(pruned)));
            }
        }

        // Always announce completion — even a rescan that changed nothing publishes this so the tile /
        // header can flash the artwork as an acknowledgement (the AlbumUpdated/TracksRemoved events above
        // fire only when something actually changed, so they can't confirm a no-op ran).
        messageBus.Publish(new AlbumRescanCompletedEvent(albumToRescan.Id));
    }

    // Runs inline (not Task.Run): see RescanAlbumAsync — the bus's serial queue is the concurrency guard
    // for the shared album DB and cache, and the publisher never blocks on us.
    public async Task DeleteAlbumAsync(DeleteAlbumRequestEvent e)
    {
        if (!cache.TryGet(e.Id, out var albumToDelete))
        {
            logger.LogWarning("DeleteAlbum: album {Id} not found in cache", e.Id);
            return;
        }

        // Work out what the album owns on disk BEFORE its rows go: the paths come from the track rows, and
        // the grid's cached snapshot is track-less. Only needed when files are to be deleted.
        var ownedPaths = e.Scope == FileDeletionScope.None
            ? []
            : await WithRepositoryAsync(async (repo, _) =>
                await repo.GetAlbumByIdReadOnlyAsync(e.Id) is { } withTracks
                    ? AlbumFileInventory.OwnedPaths(withTracks, mediaPoolService)
                    : (IReadOnlyList<string>) []);

        // DB-first: removing the library entry is the atomic step. If the optional file
        // delete then fails we are left with orphaned files (harmless, recoverable) rather
        // than a ghost album row pointing at missing files.
        var removedTrackIds = await WithRepositoryAsync(async (repo, unitOfWork) =>
        {
            var ids = await repo.DeleteAlbumAsync(albumToDelete.Id);
            await unitOfWork.SaveChangesAsync();
            return ids;
        });
        cache.Remove(e.Id);

        // Keep the persisted index in step with the delete; otherwise the stale album doc would
        // force a full re-index on the next launch (the album-count freshness check would fail).
        searchService.RemoveAlbumsFromSearchIndex(albumToDelete.Id);
        searchService.RemoveTracksFromSearchIndex(removedTrackIds);

        messageBus.Publish(new AlbumRemovedEvent(albumToDelete.Id));

        if (e.Scope == FileDeletionScope.None)
        {
            return;
        }

        var albumDir = mediaPoolService.Resolve(albumToDelete.MediaPoolId, albumToDelete.DirectoryPath);

        // Safety: only ever delete a fully-resolved absolute path. A relative path (or a pool that has gone)
        // means resolution failed, and deleting it would target the process working directory.
        if (mediaPoolService.GetById(albumToDelete.MediaPoolId) is not { } pool || !Path.IsPathRooted(albumDir))
        {
            return;
        }

        try
        {
            // Removes what the album owns and, unless the user asked for the whole folder, nothing else —
            // a folder shared with retro tunes or the user's own files keeps them. Each removal honours the
            // "move deleted files to the Trash" preference; permanent delete when off.
            await folderContentRemover.RemoveAsync(albumDir, ownedPaths, e.Scope, pool.RootPath);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "DeleteAlbum: failed to delete files under '{Path}'", albumDir);
            messageBus.Publish(new AlbumDeleteFailedEvent(albumToDelete.Id,
                $"The album was removed from your library, but its files could not be deleted. {FriendlyError.Describe(ex)}"));
        }
    }

    // A media pool was deleted: hard-cascade its albums out of the library so no orphaned rows (pointing at a
    // pool that no longer exists) linger. DB-only — the pool's files are never touched here, deletion removes
    // library entries alone. Reuses DeleteAlbumAsync per album so genre-index rows and track ids are handled
    // exactly as a single delete does; the per-album AlbumRemovedEvent drops its grid tile, and one
    // TracksRemovedEvent lets playlists and the track index drop the gone tracks.
    public async Task RemovePoolAsync(MediaPoolRemovedEvent e)
    {
        var albumIds = await WithRepositoryAsync((repo, _) => repo.GetAlbumIdsInPoolAsync(e.PoolId));
        if (albumIds.Count == 0)
        {
            return;
        }

        var removedTrackIds = await WithRepositoryAsync(async (repo, unitOfWork) =>
        {
            var trackIds = new List<TrackId>();
            foreach (var albumId in albumIds)
            {
                trackIds.AddRange(await repo.DeleteAlbumAsync(albumId));
            }

            await unitOfWork.SaveChangesAsync();
            return trackIds;
        });

        foreach (var albumId in albumIds)
        {
            cache.Remove(albumId);
            messageBus.Publish(new AlbumRemovedEvent(albumId));
        }

        searchService.RemoveAlbumsFromSearchIndex(albumIds);
        searchService.RemoveTracksFromSearchIndex(removedTrackIds);

        // Chunk the removed-tracks notification: a whole-pool purge can carry far more ids than a single album
        // delete ever did, and the playlist cleanup that consumes it runs a WHERE-IN that a huge id set would
        // overflow (SQLite's parameter limit).
        foreach (var batch in removedTrackIds.Chunk(TrackRemovalBatchSize))
        {
            messageBus.Publish(new TracksRemovedEvent([..batch]));
        }

        logger.LogInformation(
            "Removed {AlbumCount} albums ({TrackCount} tracks) after media pool {PoolId} was deleted",
            albumIds.Count, removedTrackIds.Count, e.PoolId);
    }

    private void LogScanErrors(IReadOnlyCollection<string> errors, string context)
    {
        if (errors.Count > 0)
        {
            logger.LogWarning("Scan of '{Context}' completed with {ErrorCount} error(s)", context, errors.Count);
        }
    }

    // Scans a directory into the library via a freshly-scoped repository and returns the albums
    // discovered (empty if the pool no longer exists). Indexing and artwork are left to the caller —
    // they differ between the rip and merge flows.
    private async Task<List<Models.Album>> ScanDirectoryIntoLibraryAsync(MediaPoolId poolId, string directory)
    {
        var pool = mediaPoolService.GetById(poolId);
        if (pool is null)
        {
            return [];
        }

        var newAlbums = new List<Models.Album>();
        var errors = new List<string>();
        await WithRepositoryAsync((repo, unitOfWork) =>
            scanner.ScanDirectoryAsync(repo, unitOfWork, pool, directory, newAlbums, errors));
        LogScanErrors(errors, directory);
        return newAlbums;
    }

    // Single place that scopes an IAlbumRepository for one unit of work, mirroring the write-through
    // pattern in MediaPoolService. The repository (and its DbContext) never escape the action, so the
    // scope is safe to dispose the moment it completes.
    private async Task WithRepositoryAsync(Func<IAlbumRepository, IUnitOfWork<AlbumContext>, Task> action)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>();
        await action(repository, unitOfWork);
    }

    private async Task<T> WithRepositoryAsync<T>(Func<IAlbumRepository, IUnitOfWork<AlbumContext>, Task<T>> action)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>();
        return await action(repository, unitOfWork);
    }
}