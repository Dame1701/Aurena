// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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

    private readonly List<string> _errors = [];
    private readonly ILogger _logger;
    private readonly IMemoryMessageBus _messageBus;

    private readonly List<Models.Album> _newAlbums = [];
    private readonly Action _onCompleted;

    // The pools whose root exists on disk this scan — the only pools in scope for orphan pruning, so an
    // unmounted/inaccessible pool is never mistaken for "all its albums were deleted".
    private readonly List<MediaPool> _pools;
    private readonly IAlbumReader _reader;
    private readonly IAlbumWriter _writer;
    private readonly ITrackScanService _scanner;
    private readonly ScanScope<AlbumContext> _scope;
    private readonly IAlbumSearchIndex _searchService;
    private bool _disposed;
    private int _itemsChanged;

    internal AlbumScanSession(
        ScanScope<AlbumContext> scope,
        IAlbumReader reader,
        IAlbumWriter writer,
        List<MediaPool> pools,
        ITrackScanService scanner,
        IAlbumSearchIndex searchService,
        IMemoryMessageBus messageBus,
        ILogger logger,
        Action onCompleted)
    {
        _scope = scope;
        _reader = reader;
        _writer = writer;
        _pools = pools;
        _scanner = scanner;
        _searchService = searchService;
        _messageBus = messageBus;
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
            _writer, _scope.UnitOfWork, unit.Pool, unit.Directory, unit.Files,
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
        _searchService.IndexAlbums(_newAlbums.Select(Models.AlbumSnapshot.From));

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
        var staleByAlbum = new List<(AlbumId AlbumId, MediaPool Pool, HashSet<string> Keep)>();

        await foreach (var album in _reader.GetAllAlbumsWithTracksAsyncEnumerable())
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
                staleByAlbum.Add((album.Id, pool, keep));
            }
        }

        if (albumsToDelete.Count == 0 && staleByAlbum.Count == 0)
        {
            return;
        }

        var removedTrackIds = new List<TrackId>();
        foreach (var album in albumsToDelete)
        {
            removedTrackIds.AddRange(await _writer.DeleteAlbumAsync(album.Id));
        }

        foreach (var (albumId, _, keep) in staleByAlbum)
        {
            removedTrackIds.AddRange(await _writer.RemoveStaleTracksAsync(albumId, keep));
        }

        await _scope.UnitOfWork.SaveChangesAsync(CancellationToken.None);

        // Announce the prune; the album lane drops the cache and index entries (AlbumRemovals).
        _messageBus.PublishAlbumsRemoved(albumsToDelete.Select(a => a.Id), removedTrackIds);
        foreach (var (albumId, pool, _) in staleByAlbum)
        {
            await _messageBus.PublishAlbumTrimmedAsync(_reader, albumId, pool);
        }

        _logger.LogInformation(
            "Album scan pruned {AlbumCount} removed album(s) and {TrackCount} orphaned track(s)",
            albumsToDelete.Count, removedTrackIds.Count);
    }
}