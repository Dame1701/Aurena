// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Albums;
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
    bool HasFolderMove,
    int FileCount,
    Models.Album? Album,
    Models.AlbumSidecar? ProposedAlbumSidecar,
    Models.AlbumSidecar? OriginalAlbumSidecar);

// The save's outcome. NewDirectoryPath/NewTrackPaths report what a folder move changed so the caller can
// apply it to the in-memory model — the coordinator deliberately does not mutate the passed-in album.
internal sealed record AlbumSaveResult(
    Models.AlbumSidecar? WrittenAlbumSidecar,
    bool Conflict = false,
    string? NewDirectoryPath = null,
    IReadOnlyDictionary<TrackId, string>? NewTrackPaths = null);

internal interface IAlbumSaveCoordinator
{
    Task<AlbumSaveResult> ExecuteAsync(ISaveAlbumProgressReporter reporter, AlbumSaveRequest request);
}

internal sealed class AlbumSaveCoordinator(
    IMediaPoolService mediaPoolService,
    ISidecarService sidecarService,
    IAlbumFolderSyncService folderSyncService,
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

        var lookup = poolLookup;
        await Task.WhenAll(writtenSnapshots.Select(s =>
        {
            var absPath = FileUtilities.ToAbsolutePath(lookup[s.MediaPoolId], s.FilePath);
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

        AlbumFolderSyncResult? syncResult = null;
        IReadOnlyDictionary<TrackId, string>? newRelativePaths = null;
        string? newDirectoryPath = null;

        if (request.HasFolderMove)
        {
            reporter.BeginStage(SaveAlbumStage.MovingFiles);

            var moveProgress = new Progress<(int Current, string FileName)>(p =>
                reporter.ReportMoveProgress(p.Current, request.FileCount, p.FileName));

            syncResult = await folderSyncService.SyncFolderAsync(
                request.Album!, request.CollectionArtist, request.CollectionName, moveProgress, CancellationToken.None);

            if (syncResult.Error is not null)
            {
                reporter.FailStage(SaveAlbumStage.MovingFiles, syncResult.Error);
                return new AlbumSaveResult(writtenAlbumSidecar);
            }

            if (syncResult.Moved && syncResult.NewDirectory is not null)
            {
                newRelativePaths = syncResult.NewRelativePaths;
                newDirectoryPath = newRelativePaths is { Count: > 0 }
                    ? Path.GetDirectoryName(newRelativePaths.Values.First())
                    : null;

                poolLookup = (await mediaPoolService.GetAllAsync())
                    .ToDictionary(p => p.Id, p => p.RootPath);
            }

            reporter.CompleteStage(SaveAlbumStage.MovingFiles);
        }

        reporter.BeginStage(SaveAlbumStage.UpdatingDatabase);

        if (request.Album is { } albumDb)
        {
            var allPaths = writtenSnapshots
                .Select(s =>
                {
                    var root = poolLookup[s.MediaPoolId];
                    return newRelativePaths is not null && newRelativePaths.TryGetValue(s.Id, out var rel)
                        ? FileUtilities.ToAbsolutePath(root, rel)
                        : FileUtilities.ToAbsolutePath(root, s.FilePath);
                })
                .ToList();

            var trackUpdates = snapshots.Select(s => new TrackDetailUpdate(
                    s.Id, s.EditName, int.TryParse(s.EditIndex, out var i) ? i : 0, s.DiscNumber,
                    s.Sidecar?.MbRecordingId))
                .ToList();

            // Album fields, every track's details and any moved paths commit as one transaction, gated by
            // the version the editor loaded (albumDb is the edit-session album). A conflict — another writer
            // changed the row since the user opened it — rolls the whole edit back rather than leaving the
            // album renamed but its tracks half-updated, and we skip the dependent search writes below.
            var outcome = await trackIdentificationService.SaveAlbumEditAsync(
                albumDb.Id, request.CollectionName, request.CollectionArtist, request.ParsedYear, allPaths,
                trackUpdates, newRelativePaths, albumDb.Version, newDirectoryPath);

            if (outcome == AlbumUpdateOutcome.Conflict)
            {
                reporter.CompleteStage(SaveAlbumStage.UpdatingDatabase);
                return new AlbumSaveResult(writtenAlbumSidecar, true);
            }

            // The Lucene index is otherwise only written during a scan/rip, so an edited title would
            // stay searchable under its old (scan-time) name. Re-index with the just-saved values
            // (keyed on AlbumId/TrackId, so this is an in-place replace) to keep search in sync.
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

        if (request.HasFolderMove && syncResult?.OldDirectory is not null
                                  && firstPooled is not null && poolLookup.TryGetValue(firstPooled.MediaPoolId, out var poolRoot))
        {
            reporter.BeginStage(SaveAlbumStage.RemovingOldFolder);
            await folderSyncService.QueueFolderDeletionAsync(syncResult.OldDirectory, poolRoot);
            reporter.CompleteStage(SaveAlbumStage.RemovingOldFolder);
        }

        return new AlbumSaveResult(
            writtenAlbumSidecar, NewDirectoryPath: newDirectoryPath, NewTrackPaths: newRelativePaths);
    }
}