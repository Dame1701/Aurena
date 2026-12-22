// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Metadata;
using Albums.Plugin.Search;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tracks;

internal sealed record TrackSaveSnapshot(
    TrackId Id,
    MediaPoolId MediaPoolId,
    string FilePath,
    int DiscNumber,
    string EditName,
    int Index,
    TrackSidecar? Sidecar)
{
    // The snapshots a save persists, from each track's current edit fields. Parsed once with
    // TrackEditFields.ParseNumber so every consumer of a snapshot sees the same index and disc.
    internal static IReadOnlyList<TrackSaveSnapshot> FromTracks(IEnumerable<TrackViewModel> tracks)
        => tracks.Select(vm => new TrackSaveSnapshot(
            vm.Track.Id,
            vm.Track.MediaPoolId,
            vm.Track.FilePath,
            TrackEditFields.ParseNumber(vm.Edit.DiscNumber, vm.Track.DiscNumber),
            vm.Edit.Name,
            TrackEditFields.ParseNumber(vm.Edit.Index, vm.Track.Index),
            vm.ProposedSidecar ?? vm.OriginalSidecar)).ToList();
}

internal sealed record AlbumSaveRequest(
    IReadOnlyList<TrackSaveSnapshot> Snapshots,
    string CollectionName,
    string CollectionArtist,
    uint ParsedYear,
    AlbumId? AlbumId,
    Guid ExpectedVersion,
    AlbumSidecar? ProposedAlbumSidecar,
    AlbumSidecar? OriginalAlbumSidecar);

internal enum AlbumSaveStatus
{
    Saved,

    // Another writer changed the album since the editor loaded it; the edit was rejected.
    Conflict,

    // The album could not be written (a database error, or the album was deleted); nothing was saved.
    Failed
}

// The save's outcome. A folder move is no longer part of the save — it is a separate relocation workflow the
// caller enqueues (§12.2) — so this only reports the written album sidecar and whether the commit landed.
internal sealed record AlbumSaveResult(
    AlbumSidecar? WrittenAlbumSidecar,
    AlbumSaveStatus Status = AlbumSaveStatus.Saved);

internal interface IAlbumSaveCoordinator
{
    Task<AlbumSaveResult> ExecuteAsync(AlbumSaveRequest request);
}

// The metadata half of a save: commit the album/track details in one version-gated transaction, then write
// each track's sidecar and the album sidecar. The database goes first because it is the one write that can be
// refused (a concurrent edit, a failure); a refused save must leave no new sidecars behind. Location-independent,
// so it commits immediately (§9.1); moving the on-disk folder to match a rename is a separate recoverable
// workflow the caller enqueues afterwards (§12.2).
internal sealed class AlbumSaveCoordinator(
    IMediaPoolService mediaPoolService,
    ISidecarService sidecarService,
    IAlbumEditStore albumEditStore,
    IAlbumSearchIndex searchService) : IAlbumSaveCoordinator
{
    public async Task<AlbumSaveResult> ExecuteAsync(AlbumSaveRequest request)
    {
        var poolLookup = (await mediaPoolService.GetAllAsync()).ToDictionary(p => p.Id, p => p.RootPath);

        if (request.AlbumId is { } albumId)
        {
            var outcome = await CommitAsync(request, albumId, poolLookup);
            if (outcome != AlbumUpdateOutcome.Updated)
            {
                return new AlbumSaveResult(
                    null, outcome == AlbumUpdateOutcome.Conflict ? AlbumSaveStatus.Conflict : AlbumSaveStatus.Failed);
            }

            ReindexForSearch(request, albumId);
        }

        await WriteTrackSidecarsAsync(request.Snapshots, poolLookup);
        return new AlbumSaveResult(await WriteAlbumSidecarAsync(request, poolLookup));
    }

    // Album fields and every track's details commit as one transaction, gated by the version the editor
    // loaded. A conflict — another writer changed the row since the user opened it — or any other failure
    // rolls the whole edit back. No path/directory change is written here: relocation is the caller's
    // separate workflow.
    private Task<AlbumUpdateOutcome> CommitAsync(
        AlbumSaveRequest request, AlbumId albumId, IReadOnlyDictionary<MediaPoolId, string> poolLookup)
    {
        var allPaths = request.Snapshots
            .Where(s => s.Sidecar is not null && poolLookup.ContainsKey(s.MediaPoolId))
            .Select(s => FileUtilities.ToAbsolutePath(poolLookup[s.MediaPoolId], s.FilePath))
            .ToList();

        var trackUpdates = request.Snapshots.Select(s => new TrackDetailUpdate(
                s.Id, s.EditName, s.Index, s.DiscNumber,
                s.Sidecar?.MbRecordingId))
            .ToList();

        return albumEditStore.SaveAlbumEditAsync(
            albumId, request.CollectionName, request.CollectionArtist, request.ParsedYear, allPaths,
            trackUpdates, expectedVersion: request.ExpectedVersion);
    }

    // The Lucene index is otherwise only written during a scan/rip, so an edited title would stay
    // searchable under its old name. Re-index with the just-saved values (keyed on AlbumId/TrackId,
    // an in-place replace) to keep search in sync.
    private void ReindexForSearch(AlbumSaveRequest request, AlbumId albumId)
    {
        var indexAlbum = Models.AlbumSnapshot.From(new Models.Album(albumId, request.CollectionName)
        {
            Artist = request.CollectionArtist
        });
        searchService.AddAlbumsToSearchIndex(indexAlbum);
        searchService.AddTracksToSearchIndex(request.Snapshots.Select(s =>
            ((ITrack)new Models.AlbumTrack(s.FilePath)
            {
                Id = s.Id,
                Name = s.EditName
            }, indexAlbum)));
    }

    private Task WriteTrackSidecarsAsync(
        IReadOnlyList<TrackSaveSnapshot> snapshots, IReadOnlyDictionary<MediaPoolId, string> poolLookup)
        => Task.WhenAll(snapshots
            .Where(s => s.Sidecar is not null && poolLookup.ContainsKey(s.MediaPoolId))
            .Select(s =>
            {
                var absPath = FileUtilities.ToAbsolutePath(poolLookup[s.MediaPoolId], s.FilePath);
                var toWrite = s.Sidecar!.Clone();
                toWrite.Title = s.EditName;
                toWrite.TrackNumber = (uint)Math.Max(s.Index, 0);
                return sidecarService.WriteAsync(absPath, toWrite);
            }));

    // The album sidecar goes beside the first track that is in a pool; null when none is.
    private async Task<AlbumSidecar?> WriteAlbumSidecarAsync(
        AlbumSaveRequest request, IReadOnlyDictionary<MediaPoolId, string> poolLookup)
    {
        var firstPooled = request.Snapshots.FirstOrDefault(s => poolLookup.ContainsKey(s.MediaPoolId));
        if (firstPooled is null)
        {
            return null;
        }

        var absFirst = FileUtilities.ToAbsolutePath(poolLookup[firstPooled.MediaPoolId], firstPooled.FilePath);
        var albumDir = Path.GetDirectoryName(absFirst);
        if (albumDir is null)
        {
            return null;
        }

        var albumSidecarToWrite = request.ProposedAlbumSidecar?.Clone()
                                  ?? request.OriginalAlbumSidecar?.Clone()
                                  ?? new AlbumSidecar();

        albumSidecarToWrite.ReleaseName = request.CollectionName;
        albumSidecarToWrite.ArtistName = request.CollectionArtist;
        if (request.ParsedYear > 0)
        {
            albumSidecarToWrite.ReleaseDate = request.ParsedYear.ToString();
        }

        await sidecarService.WriteAlbumAsync(albumDir, albumSidecarToWrite);
        return albumSidecarToWrite;
    }
}
