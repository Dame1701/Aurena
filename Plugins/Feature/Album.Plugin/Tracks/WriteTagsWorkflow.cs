// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.MediaScan;
using Album.Plugin.Metadata;
using Aurena.Core;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Tracks;

// The editor's "write tags from sidecars" action, lifted out of AlbumPersistenceViewModel: overwrite
// each file's tags from its current sidecar, then commit the matching album/track details in one
// concurrency-gated transaction. Shares the editor's host, edit session and Conflict gate.
internal sealed class WriteTagsWorkflow(
    IAlbumEditorHost host,
    TrackEditSession editSession,
    AlbumSaveConflictGate conflict,
    IEditorDialogs dialogs,
    IMediaPoolService mediaPoolService,
    ISidecarTagWriter albumTagWriter,
    ITrackIdentificationService trackIdentificationService)
{
    public async Task ExecuteAsync()
    {
        var workItems = host.Tracks
            .Where(vm => mediaPoolService.GetById(vm.Track.MediaPoolId) is not null)
            .Select(vm => (
                AbsPath: mediaPoolService.Resolve(vm.Track.MediaPoolId, vm.Track.FilePath),
                TrackName: vm.Track.Name,
                Sidecar: vm.ProposedSidecar ?? vm.OriginalSidecar
            ))
            .ToList();

        var withSidecarCount = workItems.Count(w => w.Sidecar is not null);

        var confirmed = await dialogs.ConfirmAsync(
            "Write Tags from Sidecars",
            $"This will overwrite file tags for {withSidecarCount} of {workItems.Count} track{(workItems.Count == 1 ? "" : "s")} with the current sidecar data. This cannot be undone.",
            "Write Tags");
        if (!confirmed)
        {
            return;
        }

        // Conflict gate BEFORE writing any tags to files.
        if (host.SelectedTrackCollection is Models.Album albumToTag && !await conflict.ConfirmNoConflictAsync(albumToTag))
        {
            return;
        }

        var albumSidecar = editSession.ProposedAlbumSidecar ?? editSession.OriginalAlbumSidecar;

        var dbSnapshots = host.Tracks
            .Where(vm => mediaPoolService.GetById(vm.Track.MediaPoolId) is not null)
            .Select(vm => (
                vm.Track.Id,
                Sidecar: vm.ProposedSidecar ?? vm.OriginalSidecar
            ))
            .ToList();

        await dialogs.RunWriteTagsAsync(
            workItems.Count,
            (progress, ct) => albumTagWriter.WriteTagsFromSidecarsAsync(workItems, albumSidecar, progress, ct));

        var trackUpdates = dbSnapshots
            .Where(s => s.Sidecar is not null)
            .Select(s => new TrackDetailUpdate(
                s.Id, s.Sidecar!.Title, (int)s.Sidecar.TrackNumber, (int)s.Sidecar.DiscNumber,
                s.Sidecar.MbRecordingId))
            .ToList();

        if (host.SelectedTrackCollection is Models.Album album)
        {
            // Album fields (from the album sidecar when there is one, otherwise unchanged) and every track's
            // details persist in one transaction under the album's concurrency check — rather than an album
            // update followed by N per-track commits — so a rejected save can't half-apply the sidecar data.
            var parsedYear = albumSidecar is not null
                             && albumSidecar.ReleaseDate.Length >= 4
                             && uint.TryParse(albumSidecar.ReleaseDate[..4], out var yr)
                ? yr
                : 0u;

            var outcome = await trackIdentificationService.SaveAlbumEditAsync(
                album.Id,
                albumSidecar is { ReleaseName.Length: > 0 } ? albumSidecar.ReleaseName : album.Name,
                albumSidecar is { ArtistName.Length: > 0 } ? albumSidecar.ArtistName : album.Artist,
                parsedYear > 0 ? parsedYear : album.Year,
                workItems.Select(w => w.AbsPath).ToList(),
                trackUpdates,
                expectedVersion: album.Version);

            if (outcome == AlbumUpdateOutcome.Conflict)
            {
                conflict.RaiseReloaded();
            }

            return;
        }

        // Not an album collection, so there is no album row to gate the edit against: apply the track
        // details directly.
        await Task.WhenAll(trackUpdates.Select(u => trackIdentificationService.UpdateTrackDetailsAsync(
            u.TrackId, u.Name, u.Index, u.DiscNumber, u.MbRecordingId)));
    }
}
