// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Events;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Search;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.UI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Albums;

// One album scan, start to finish, as an object the coordinator owns: it holds the DI scope, repository,
// and unit of work for the run, accumulates the new albums / errors / changed count as files stream in,
// and frees the scope on DisposeAsync. Because the coordinator disposes it in a finally, the scope is
// released even if the walk faults before CompleteScanAsync runs (structural safety, not a convention).
internal sealed class AlbumScanSession : IMediaScanSession
{
    private static readonly MediaLibraryId LibraryId = MediaLibraryIds.AlbumMediaLibraryId;

    private readonly AlbumCache _cache;
    private readonly List<string> _errors = [];
    private readonly ILogger _logger;
    private readonly IMemoryMessageBus _messageBus;

    private readonly List<Models.Album> _newAlbums = [];
    private readonly Action _onCompleted;

    // The pools whose root exists on disk this scan — the only pools in scope for orphan pruning, so an
    // unmounted/inaccessible pool is never mistaken for "all its albums were deleted".
    private readonly List<MediaPool> _pools;
    private readonly IAlbumRepository _repository;
    private readonly ITrackScanService _scanner;
    private readonly ScanScope<AlbumContext> _scope;
    private readonly ISearchService _searchService;
    private bool _disposed;
    private int _itemsChanged;

    private AlbumScanSession(
        ScanScope<AlbumContext> scope,
        IAlbumRepository repository,
        List<MediaPool> pools,
        ITrackScanService scanner,
        ISearchService searchService,
        IMemoryMessageBus messageBus,
        AlbumCache cache,
        ILogger logger,
        Action onCompleted)
    {
        _scope = scope;
        _repository = repository;
        _pools = pools;
        _scanner = scanner;
        _searchService = searchService;
        _messageBus = messageBus;
        _cache = cache;
        _logger = logger;
        _onCompleted = onCompleted;
    }

    public async Task ConsumeAsync(ScanUnit unit, IProgress<int> progress, CancellationToken ct)
    {
        // Tick the hub's progress per file, and surface each added/updated track to the right pool tab —
        // one found row per changed file (its title over the album name, path to the file itself), matching
        // the loudness pass's per-file granularity; itemsChanged tallies them so completion can gate the
        // artwork sweep.
        var reporter = new ScanProgressReporter(
            () => progress.Report(1),
            (album, track, status) =>
            {
                _itemsChanged++;
                _messageBus.Publish(new MediaScanItemFoundEvent(
                    LibraryId, album.MediaPoolId, track.Name, album.Name, track.FilePath, status));
            });

        await _scanner.ScanDirectoryFilesAsync(
            _repository, _scope.UnitOfWork, unit.Pool, unit.Directory, unit.Files,
            _newAlbums, _errors, reporter, ct);
    }

    public async Task CompleteScanAsync(CancellationToken ct)
    {
        // Prune albums/tracks no longer on disk. Only on a full, non-cancelled run — a cancelled scan
        // never visited every directory, so pruning then would delete things it simply hadn't reached
        // yet.
        if (!ct.IsCancellationRequested)
        {
            await PruneOrphansAsync();
        }

        _logger.LogInformation("Album scan completed — {AlbumCount} new album(s) added", _newAlbums.Count);
        AlbumSearchIndexing.Index(_searchService, _newAlbums.Select(Models.AlbumSnapshot.From));

        // ItemsChanged gates post-scan work (the artwork sweep) and errors ride along so the hub can
        // surface them.
        _messageBus.Publish(new MediaLibraryScanCompletedEvent(LibraryId, _itemsChanged, [.. _errors]));
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _scope.DisposeAsync();
        _onCompleted();
    }

    // Opens the scan scope and its repository / unit of work, and snapshots the on-disk pools. The
    // caller owns the returned session and must dispose it; <paramref name="onCompleted" /> runs on
    // dispose (the library resets its scanner state through it).
    public static async Task<AlbumScanSession> BeginAsync(
        IServiceScopeFactory scopeFactory,
        ITrackScanService scanner,
        ISearchService searchService,
        IMemoryMessageBus messageBus,
        IMediaPoolService mediaPoolService,
        AlbumCache cache,
        ILogger logger,
        IReadOnlyCollection<MediaPoolId> scannedPoolIds,
        Action onCompleted)
    {
        var scope = ScanScope<AlbumContext>.Open(scopeFactory);
        try
        {
            var repository = scope.Services.GetRequiredService<IAlbumRepository>();
            // Only the pools this run actually walks are in scope for pruning — a pool the caller didn't
            // select is left untouched rather than reconciled against disk on a partial scan.
            var pools = (await mediaPoolService.GetAllAsync())
                .Where(p => scannedPoolIds.Contains(p.Id))
                .Where(p => Directory.Exists(p.RootPath))
                .ToList();

            return new AlbumScanSession(
                scope, repository, pools, scanner, searchService, messageBus, cache, logger, onCompleted);
        }
        catch
        {
            await scope.DisposeAsync();
            throw;
        }
    }

    // Reconciles the database against disk after a full scan: any track whose file is gone is removed,
    // and an album left with no tracks (its folder deleted or emptied) is removed entirely. Scoped to
    // pools whose root exists, so an unmounted pool can never be read as "everything deleted". Per-track
    // existence (not per-directory) keeps multi-disc albums safe when only one disc is removed.
    private async Task PruneOrphansAsync()
    {
        if (_pools.Count == 0)
        {
            return;
        }

        var poolsById = _pools.ToDictionary(p => p.Id);

        // Read-only pass first: decide what to prune without issuing writes while the stream's reader is
        // still open (one active reader per SQLite connection).
        var albumsToDelete = new List<Models.Album>();
        var staleByAlbum = new List<(AlbumId AlbumId, HashSet<string> Keep)>();

        await foreach (var album in _repository.GetAllAlbumsWithTracksAsyncEnumerable())
        {
            if (!poolsById.TryGetValue(album.MediaPoolId, out var pool))
            {
                // Pool not in scope this scan (unmounted, or removed from config) — leave it untouched.
                continue;
            }

            // A folder that has since been opted out of the scan (e.g. a podcast download area that gained
            // its marker after being scanned once) is pruned even though its files still exist on disk —
            // the per-track existence check below would otherwise keep it. This clears albums that a past
            // scan mistakenly created before the folder was excluded.
            if (MediaScanExclusion.IsExcluded(pool.ToAbsolute(album.DirectoryPath)))
            {
                albumsToDelete.Add(album);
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
            removedTrackIds.AddRange(await _repository.DeleteAlbumAsync(album.Id));
        }

        foreach (var (albumId, keep) in staleByAlbum)
        {
            removedTrackIds.AddRange(await _repository.RemoveStaleTracksAsync(albumId, keep));
        }

        await _scope.UnitOfWork.SaveChangesAsync(CancellationToken.None);

        // Keep the in-memory cache, search index and grid in step with the prune.
        if (albumsToDelete.Count > 0)
        {
            _searchService.RemoveAlbumsFromSearchIndex(albumsToDelete.Select(a => a.Id).ToList());
            foreach (var album in albumsToDelete)
            {
                _cache.Remove(album.Id);
                _messageBus.Publish(new AlbumRemovedEvent(album.Id));
            }
        }

        if (removedTrackIds.Count > 0)
        {
            _searchService.RemoveTracksFromSearchIndex(removedTrackIds);
            _messageBus.Publish(new TracksRemovedEvent(removedTrackIds.ToImmutableArray()));
        }

        // A deleted album says so with AlbumRemovedEvent above, but an album that merely LOST tracks announced
        // only the track ids — and those name no album, so the hydration cache and any open track list went on
        // showing files that are no longer on disk. Same fix, and same reason, as the single-album rescan.
        foreach (var (albumId, _) in staleByAlbum)
        {
            if (await _repository.GetAlbumByIdAsync(albumId) is not { } pruned)
            {
                continue;
            }

            pruned.MediaPool = poolsById.GetValueOrDefault(pruned.MediaPoolId);
            _messageBus.Publish(new AlbumUpdatedEvent(Models.AlbumSnapshot.From(pruned)));
        }

        _logger.LogInformation(
            "Album scan pruned {AlbumCount} removed album(s) and {TrackCount} orphaned track(s)",
            albumsToDelete.Count, removedTrackIds.Count);
    }
}