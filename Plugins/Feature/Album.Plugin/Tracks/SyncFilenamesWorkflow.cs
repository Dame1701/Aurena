// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Albums;
using Album.Plugin.Events;
using Album.Plugin.MediaScan;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Tracks;

// The editor's "sync filenames" action, lifted out of AlbumPersistenceViewModel: rename each track's
// file to match its saved index + title, skipping locked files, then re-point the in-memory tracks and
// persist the new paths. Shares the editor's host and edit session.
internal sealed class SyncFilenamesWorkflow(
    IAlbumEditorHost host,
    TrackEditSession editSession,
    IEditorDialogs dialogs,
    IMediaPoolService mediaPoolService,
    IAlbumFolderSyncService folderSyncService,
    IAudioPlayService audioPlayService,
    ITrackIdentificationService trackIdentificationService,
    IMemoryMessageBus messageBus)
{
    public async Task ExecuteAsync()
    {
        if (host.SelectedTrackCollection is not Models.Album album)
        {
            return;
        }

        var pools = await mediaPoolService.GetAllAsync();
        var poolLookup = pools.ToDictionary(p => p.Id, p => p.RootPath);

        var plan = folderSyncService.PlanFilenameSync(host.Tracks.Select(vm => vm.Track).ToList(), poolLookup);
        if (plan.Renames.Count == 0)
        {
            return;
        }

        if (audioPlayService.PlayingTrackCollection?.CollectionId == album.CollectionId)
        {
            audioPlayService.Stop();
        }

        if (plan.LockedFileNames.Count > 0)
        {
            var message =
                $"The following files are in use and cannot be renamed:\n{string.Join("\n", plan.LockedFileNames)}\n\nRename the remaining files?";
            var proceed = await dialogs.ConfirmAsync("Files In Use", message, "Rename Others");
            if (!proceed)
            {
                return;
            }
        }

        var result = folderSyncService.ExecuteFilenameSync(plan);

        foreach (var (fileName, error) in result.Failures)
        {
            await dialogs.ConfirmAsync("Rename Failed", $"Could not rename '{fileName}': {error}", "OK");
        }

        if (result.NewRelativePaths.Count == 0)
        {
            return;
        }

        var tracksById = host.Tracks.ToDictionary(vm => vm.Track.Id);
        foreach (var (trackId, absPath) in result.NewAbsolutePaths)
        {
            if (tracksById.TryGetValue(trackId, out var vm))
            {
                vm.Track.FilePath = absPath;
            }
        }

        await trackIdentificationService.UpdateTrackFilePathsAsync(result.NewRelativePaths);
        editSession.RecaptureTrackState();
        messageBus.Publish(new AlbumUpdatedEvent(Models.AlbumSnapshot.From(album)));
    }
}