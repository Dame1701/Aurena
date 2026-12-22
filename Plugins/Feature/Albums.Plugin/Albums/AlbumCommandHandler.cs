// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Albums.Plugin.Artwork;
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Events;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Search;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.Models;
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
// subscriber of the album mutations on purpose (its serial queue is the concurrency guard for the shared album DB + cache),
// so all Subscribe/SubscribeAsync wiring stays there and delegates each body to this class. The bus
// is injected for publishing results only, never for subscribing.
internal sealed class AlbumCommandHandler(IServiceScopeFactory serviceScopeFactory,
    IMemoryMessageBus messageBus,
    IArtworkService artworkService,
    IAlbumSearchIndex searchService,
    ITrackScanService scanner,
    IMediaPoolService mediaPoolService,
    IFolderContentRemover folderContentRemover,
    AlbumCache cache,
    ILogger<AlbumCommandHandler> logger)
{

    public void OnAlbumAdded(AlbumAddedEvent e)
    {
        cache.Upsert(e.Album);
    }

    // Whoever removed the album announces it (AlbumRemovals); the lane drops it from the working set here.
    public void OnAlbumRemoved(AlbumRemovedEvent e)
    {
        cache.Remove(e.Id);
        searchService.RemoveAlbumsFromSearchIndex(e.Id);
    }

    public void OnTracksRemoved(TracksRemovedEvent e)
    {
        searchService.RemoveTracksFromSearchIndex(e.TrackIds);
    }

    public void OnAlbumUpdated(AlbumUpdatedEvent e)
    {
        cache.Upsert(e.Album);
        searchService.IndexAlbums([e.Album]);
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

        var album = await WithRepositoryAsync((reader, _, _) =>
            reader.FindAlbumByLocationReadOnlyAsync(e.PoolId, pool.ToRelative(e.OutputDirectory)));
        if (album is null)
        {
            logger.LogWarning("Rip completed: no album at '{Directory}' to finalise", e.OutputDirectory);
            return;
        }

        searchService.IndexAlbums([Models.AlbumSnapshot.From(album)]);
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
        searchService.IndexAlbums([Models.AlbumSnapshot.From(finalAlbum)]);

        await artworkService.GetArtwork(finalAlbum);

        messageBus.PublishOpenCollection(finalAlbum);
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

        var pool = mediaPoolService.GetById(albumToRescan.MediaPoolId);
        if (pool is null)
        {
            return;
        }

        var rescanned = await WithRepositoryAsync(async (reader, writer, unitOfWork) =>
        {
            // Resident albums are track-less, so reload the full album to discover its track
            // directories (a multi-disc album can span sub-directories under DirectoryPath).
            if (await reader.GetAlbumByIdReadOnlyAsync(albumToRescan.Id) is not { } fullAlbum)
            {
                return false;
            }

            var folders = AlbumFolderInventory.FoldersToWalk(fullAlbum, albumToRescan.DirectoryPath, pool);
            var currentRelativePaths = AlbumFolderInventory.CurrentAudioFiles(folders, pool);

            // Scan/add before pruning stale tracks so live tracks are never transiently missing
            // if the scan fails partway; the two sets are disjoint (gone vs present on disk).
            await ScanFoldersAsync(writer, unitOfWork, pool, folders, albumToRescan.DirectoryPath);
            await PruneStaleTracksAsync(reader, writer, unitOfWork, albumToRescan.Id, currentRelativePaths, pool);
            return true;
        });

        if (rescanned)
        {
            // Always announce completion — even a rescan that changed nothing publishes this so the tile /
            // header can flash the artwork as an acknowledgement (the AlbumUpdated/TracksRemoved events
            // fire only when something actually changed, so they can't confirm a no-op ran).
            messageBus.Publish(new AlbumRescanCompletedEvent(albumToRescan.Id));
        }
    }

    private async Task ScanFoldersAsync(
        IAlbumWriter albumWriter, IUnitOfWork<AlbumContext> unitOfWork, MediaPool pool,
        IReadOnlyList<string> folders, string albumDirectory)
    {
        var newAlbums = new List<Models.Album>();
        var errors = new List<string>();
        foreach (var dir in folders.Where(Directory.Exists))
        {
            await scanner.ScanDirectoryAsync(albumWriter, unitOfWork, pool, dir, newAlbums, errors);
        }

        LogScanErrors(errors, albumDirectory);
        searchService.IndexAlbums(newAlbums.Select(Models.AlbumSnapshot.From));
    }

    // Drops the rows whose files are gone and tells the rest of the app the album lost tracks.
    private async Task PruneStaleTracksAsync(
        IAlbumReader albumReader, IAlbumWriter albumWriter, IUnitOfWork<AlbumContext> unitOfWork, AlbumId albumId,
        HashSet<string> currentRelativePaths, MediaPool pool)
    {
        var removedIds = await albumWriter.RemoveStaleTracksAsync(albumId, currentRelativePaths);
        await unitOfWork.SaveChangesAsync();
        if (removedIds.Count > 0)
        {
            messageBus.PublishTracksRemoved(removedIds);
            await messageBus.PublishAlbumTrimmedAsync(albumReader, albumId, pool);
        }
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
            : await WithRepositoryAsync(async (reader, _, _) =>
                await reader.GetAlbumByIdReadOnlyAsync(e.Id) is { } withTracks
                    ? AlbumFileInventory.OwnedPaths(withTracks, mediaPoolService)
                    : (IReadOnlyList<string>) []);

        // DB-first: removing the library entry is the atomic step. If the optional file
        // delete then fails we are left with orphaned files (harmless, recoverable) rather
        // than a ghost album row pointing at missing files.
        var removedTrackIds = await WithRepositoryAsync(async (_, writer, unitOfWork) =>
        {
            var ids = await writer.DeleteAlbumAsync(albumToDelete.Id);
            await unitOfWork.SaveChangesAsync();
            return ids;
        });

        messageBus.PublishAlbumsRemoved([albumToDelete.Id], removedTrackIds);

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
    // library entries alone. The per-album AlbumRemovedEvent drops its tile, cache and index entries, and the
    // TracksRemovedEvent lets playlists and the track index drop the gone tracks.
    public async Task RemovePoolAsync(MediaPoolRemovedEvent e)
    {
        var albumIds = await WithRepositoryAsync((reader, _, _) => reader.GetAlbumIdsInPoolAsync(e.PoolId));
        if (albumIds.Count == 0)
        {
            return;
        }

        var removedTrackIds = await WithRepositoryAsync(async (_, writer, unitOfWork) =>
        {
            var trackIds = new List<TrackId>();
            foreach (var albumId in albumIds)
            {
                trackIds.AddRange(await writer.DeleteAlbumAsync(albumId));
            }

            await unitOfWork.SaveChangesAsync();
            return trackIds;
        });

        messageBus.PublishAlbumsRemoved(albumIds, removedTrackIds);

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
        await WithRepositoryAsync((_, writer, unitOfWork) =>
            scanner.ScanDirectoryAsync(writer, unitOfWork, pool, directory, newAlbums, errors));
        LogScanErrors(errors, directory);
        return newAlbums;
    }

    // Single place that scopes the album reader and writer for one unit of work, mirroring the write-through
    // pattern in MediaPoolService. The repository (and its DbContext) never escape the action, so the
    // scope is safe to dispose the moment it completes.
    private async Task WithRepositoryAsync(
        Func<IAlbumReader, IAlbumWriter, IUnitOfWork<AlbumContext>, Task> action)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var provider = scope.ServiceProvider;
        await action(provider.GetRequiredService<IAlbumReader>(), provider.GetRequiredService<IAlbumWriter>(),
            provider.GetRequiredService<IUnitOfWork<AlbumContext>>());
    }

    private async Task<T> WithRepositoryAsync<T>(
        Func<IAlbumReader, IAlbumWriter, IUnitOfWork<AlbumContext>, Task<T>> action)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var provider = scope.ServiceProvider;
        return await action(provider.GetRequiredService<IAlbumReader>(), provider.GetRequiredService<IAlbumWriter>(),
            provider.GetRequiredService<IUnitOfWork<AlbumContext>>());
    }
}