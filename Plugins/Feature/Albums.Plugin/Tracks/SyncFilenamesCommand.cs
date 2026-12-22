// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using Albums.Plugin.Albums;
using Albums.Plugin.Events;
using Albums.Plugin.MediaScan;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tracks;

// The editor's "sync filenames" action, lifted out of AlbumPersistenceViewModel: rename each track's
// file to match its saved index + title, skipping locked files, then re-point the in-memory tracks and
// persist the new paths. Shares the editor's host and edit session.
internal sealed class SyncFilenamesCommand(
    IEditorDialogs dialogs,
    IMediaPoolService mediaPoolService,
    IAlbumFolderSyncService folderSyncService,
    IAudioPlayService audioPlayService,
    IAlbumEditStore albumEditStore,
    IMemoryMessageBus messageBus)
{
    public async Task ExecuteAsync(EditorContext editor)
    {
        var (host, editSession, _) = editor;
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

        audioPlayService.StopIfPlaying(album);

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

        if (result.Failures.Count > 0)
        {
            var failures = string.Join("\n", result.Failures.Select(f => $"'{f.FileName}': {f.Error}"));
            await dialogs.AlertAsync("Rename Failed", $"These files could not be renamed:\n{failures}");
        }

        if (result.NewRelativePaths.Count == 0)
        {
            return;
        }

        var tracksById = host.Tracks.ToDictionary(vm => vm.Track.Id);
        foreach (var (trackId, relativePath) in result.NewRelativePaths)
        {
            if (tracksById.TryGetValue(trackId, out var vm))
            {
                vm.Track.FilePath = relativePath;
            }
        }

        await albumEditStore.UpdateTrackFilePathsAsync(result.NewRelativePaths);
        editSession.RebaselineTracks();
        messageBus.Publish(new AlbumUpdatedEvent(Models.AlbumSnapshot.From(album)));
    }
}