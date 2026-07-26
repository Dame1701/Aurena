// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.MediaScan;
using Album.Plugin.Metadata;
using Album.Plugin.Search;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Tracks;

internal sealed record TrackSaveSnapshot(
    TrackId Id,
    MediaPoolId MediaPoolId,
    string FilePath,
    int DiscNumber,
    string EditName,
    string EditIndex,
    Models.TrackSidecar? Sidecar);

internal sealed record AlbumSaveRequest(
    IReadOnlyList<TrackSaveSnapshot> Snapshots,
    string CollectionName,
    string CollectionArtist,
    uint ParsedYear,
    Models.Album? Album,
    Models.AlbumSidecar? ProposedAlbumSidecar,
    Models.AlbumSidecar? OriginalAlbumSidecar);

// The save's outcome. A folder move is no longer part of the save — it is a separate relocation workflow the
// caller enqueues (§12.2) — so this only reports the written album sidecar and any concurrency conflict.
internal sealed record AlbumSaveResult(
    Models.AlbumSidecar? WrittenAlbumSidecar,
    bool Conflict = false);

internal interface IAlbumSaveCoordinator
{
    Task<AlbumSaveResult> ExecuteAsync(ISaveAlbumProgressReporter reporter, AlbumSaveRequest request);
}

// The metadata half of a save: write each track's sidecar + the album sidecar, then commit the album/track
// details in one version-gated transaction. Location-independent, so it commits immediately (§9.1); moving the
// on-disk folder to match a rename is a separate recoverable workflow the caller enqueues afterwards (§12.2).
internal sealed class AlbumSaveCoordinator(
    IMediaPoolService mediaPoolService,
    ISidecarService sidecarService,
    ITrackIdentificationService trackIdentificationService,
    ISearchService searchService) : IAlbumSaveCoordinator
{
    public async Task<AlbumSaveResult> ExecuteAsync(ISaveAlbumProgressReporter reporter, AlbumSaveRequest request)
    {
        var snapshots = request.Snapshots;
        var poolLookup = (await mediaPoolService.GetAllAsync()).ToDictionary(p => p.Id, p => p.RootPath);

        var writtenSnapshots = snapshots
            .Where(s => s.Sidecar is not null && poolLookup.ContainsKey(s.MediaPoolId))
            .ToList();

        reporter.BeginStage(SaveAlbumStage.WritingMetadata);

        await Task.WhenAll(writtenSnapshots.Select(s =>
        {
            var absPath = FileUtilities.ToAbsolutePath(poolLookup[s.MediaPoolId], s.FilePath);
            var toWrite = new Models.TrackSidecar
            {
                MbRecordingId = s.Sidecar!.MbRecordingId,
                Title = s.EditName,
                TrackNumber = uint.TryParse(s.EditIndex, out var tn) ? tn : s.Sidecar.TrackNumber,
                DiscNumber = s.Sidecar.DiscNumber,
                Confidence = s.Sidecar.Confidence,
                FingerprintedAt = s.Sidecar.FingerprintedAt,
                Genres = s.Sidecar.Genres
            };
            return sidecarService.WriteAsync(absPath, toWrite);
        }));

        Models.AlbumSidecar? writtenAlbumSidecar = null;
        var firstPooled = snapshots.FirstOrDefault(s => poolLookup.ContainsKey(s.MediaPoolId));
        if (firstPooled is not null)
        {
            var absFirst = FileUtilities.ToAbsolutePath(poolLookup[firstPooled.MediaPoolId], firstPooled.FilePath);
            var albumDir = Path.GetDirectoryName(absFirst);
            if (albumDir is not null)
            {
                var albumSidecarToWrite = request.ProposedAlbumSidecar?.Clone()
                                          ?? request.OriginalAlbumSidecar?.Clone()
                                          ?? new Models.AlbumSidecar();

                albumSidecarToWrite.ReleaseName = request.CollectionName;
                albumSidecarToWrite.ArtistName = request.CollectionArtist;
                if (request.ParsedYear > 0)
                {
                    albumSidecarToWrite.ReleaseDate = request.ParsedYear.ToString();
                }

                await sidecarService.WriteAlbumAsync(albumDir, albumSidecarToWrite);
                writtenAlbumSidecar = albumSidecarToWrite;
            }
        }

        reporter.CompleteStage(SaveAlbumStage.WritingMetadata);

        reporter.BeginStage(SaveAlbumStage.UpdatingDatabase);

        if (request.Album is { } albumDb)
        {
            var allPaths = writtenSnapshots
                .Select(s => FileUtilities.ToAbsolutePath(poolLookup[s.MediaPoolId], s.FilePath))
                .ToList();

            var trackUpdates = snapshots.Select(s => new TrackDetailUpdate(
                    s.Id, s.EditName, int.TryParse(s.EditIndex, out var i) ? i : 0, s.DiscNumber,
                    s.Sidecar?.MbRecordingId))
                .ToList();

            // Album fields and every track's details commit as one transaction, gated by the version the
            // editor loaded. A conflict — another writer changed the row since the user opened it — rolls the
            // whole edit back and skips the dependent search writes. No path/directory change is written here:
            // relocation is the caller's separate workflow.
            var outcome = await trackIdentificationService.SaveAlbumEditAsync(
                albumDb.Id, request.CollectionName, request.CollectionArtist, request.ParsedYear, allPaths,
                trackUpdates, expectedVersion: albumDb.Version);

            if (outcome == AlbumUpdateOutcome.Conflict)
            {
                reporter.CompleteStage(SaveAlbumStage.UpdatingDatabase);
                return new AlbumSaveResult(writtenAlbumSidecar, true);
            }

            // The Lucene index is otherwise only written during a scan/rip, so an edited title would stay
            // searchable under its old name. Re-index with the just-saved values (keyed on AlbumId/TrackId,
            // an in-place replace) to keep search in sync.
            var indexAlbum = Models.AlbumSnapshot.From(new Models.Album(albumDb.Id, request.CollectionName)
            {
                Artist = request.CollectionArtist
            });
            searchService.AddAlbumsToSearchIndex(indexAlbum);
            searchService.AddTracksToSearchIndex(snapshots.Select(s =>
                ((ITrack)new Models.AlbumTrack(s.FilePath)
                {
                    Id = s.Id,
                    Name = s.EditName
                }, indexAlbum)));
        }

        reporter.CompleteStage(SaveAlbumStage.UpdatingDatabase);

        return new AlbumSaveResult(writtenAlbumSidecar);
    }
}
