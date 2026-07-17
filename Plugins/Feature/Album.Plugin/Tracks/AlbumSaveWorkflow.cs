// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Events;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Tracks;

internal enum AlbumSaveOutcome
{
    // Nothing was written — no collection selected, or a pre-save gate was declined.
    Aborted,

    // The edit was persisted.
    Saved,

    // Another writer changed the album during the edit; nothing was applied and the user was notified.
    Conflict
}

// The metadata editor's save, lifted out of AlbumPersistenceViewModel so the whole flow reads as one
// unit and can be driven in tests without the view model. Owns the pre-save gates, the optimistic
// in-memory update, the folder-move decision, and the commit through the coordinator. The view model
// keeps only the command wiring and the bound Conflict/FolderSyncRequired state.
internal sealed class AlbumSaveWorkflow(
    IAlbumEditorHost host,
    TrackEditSession editSession,
    AlbumSaveConflictGate conflict,
    IEditorDialogs dialogs,
    EditorStateLoader stateLoader,
    IAlbumSaveCoordinator saveCoordinator,
    IAudioPlayService audioPlayService,
    IMemoryMessageBus messageBus)
{
    public async Task<AlbumSaveOutcome> ExecuteAsync()
    {
        var collection = host.SelectedTrackCollection;
        if (collection is null || !await ConfirmSaveAsync(collection))
        {
            return AlbumSaveOutcome.Aborted;
        }

        host.ResortTracks();

        var parsedYear = uint.TryParse(editSession.EditCollectionYear, out var yr)
            ? yr
            : (collection as Models.Album)?.Year ?? 0;
        var name = editSession.EditCollectionName;
        var artist = editSession.EditCollectionArtist;

        // Snapshot the edits, then mirror them onto the in-memory model so the view updates immediately.
        var snapshots = AlbumEditOperations.BuildSnapshots(host.Tracks);
        AlbumEditOperations.ApplyToInMemoryModel(collection, host.Tracks, name, artist, parsedYear);

        host.RebuildItems();
        host.SyncCollectionHeader();
        if (collection is Models.Album savedAlbum)
        {
            messageBus.Publish(new AlbumUpdatedEvent(Models.AlbumSnapshot.From(savedAlbum)));
        }

        // Capture the pre-save originals before recapturing the baseline, so the folder-move decision can
        // still see whether the name/artist changed.
        var (preSaveName, preSaveArtist) = (editSession.OriginalName, editSession.OriginalArtist);
        RecaptureEditBaseline(name, artist, parsedYear);

        var request = PrepareSaveRequest(collection, snapshots, name, artist, parsedYear, preSaveName, preSaveArtist);
        return await RunCoordinatorSaveAsync(request);
    }

    // The pre-save gates: warn about unreviewed sidecar changes, warn when the album's folder is missing
    // (so a rename can't move the files), then surface a concurrent edit before anything is written.
    // Returns false to abort the save.
    private async Task<bool> ConfirmSaveAsync(TrackCollection collection)
    {
        var unreviewedCount = host.Tracks.Count(vm => vm.HasSidecarChanges);
        if (unreviewedCount > 0)
        {
            var proceed = await dialogs.ConfirmAsync(
                "Unreviewed Changes",
                $"{unreviewedCount} track{(unreviewedCount == 1 ? " has" : "s have")} unreviewed sidecar changes. Continue saving anyway?",
                "Save Anyway");
            if (!proceed)
            {
                return false;
            }
        }

        if (collection is not Models.Album album)
        {
            return true;
        }

        // A rename normally moves the album's folder to match the new name/artist. If that folder is
        // missing, the move is silently skipped and only the library/metadata are updated — so warn
        // rather than let the user believe the files were relocated when they were not.
        var nameOrArtistChanged = editSession.EditCollectionName != editSession.OriginalName
                                  || editSession.EditCollectionArtist != editSession.OriginalArtist;
        if (nameOrArtistChanged || editSession.FolderSyncPending)
        {
            var dir = stateLoader.ResolveAlbumDir(album);
            if ((dir is null || !Directory.Exists(dir)) && !await dialogs.ConfirmAsync(
                    "Album Folder Not Found",
                    $"The album's folder could not be found:\n{dir}\n\nIts files cannot be moved, but the library and metadata will still be updated. Continue?",
                    "Update Anyway"))
            {
                return false;
            }
        }

        // Conflict gate BEFORE any sidecar/file writes, so a concurrent change is surfaced while nothing
        // has been overwritten yet.
        return await conflict.ConfirmNoConflictAsync(album);
    }

    // Resets the edit session to a clean baseline at the just-saved values: tears down the change
    // subscriptions, clears each track's edit fields, recaptures the originals, then re-subscribes.
    private void RecaptureEditBaseline(string name, string artist, uint year)
    {
        editSession.ResetSubscriptions();

        foreach (var vm in host.Tracks)
        {
            vm.ResetEditFields();
            vm.IsEditMode = true;
        }

        host.UpdateMoveability();
        editSession.CaptureOriginals(name, artist, year > 0 ? year.ToString() : string.Empty);
        editSession.SubscribeAll();
    }

    // Decides whether the album folder must move (name/artist changed, or a sync was explicitly
    // requested, and there are files to move), stops playback if so, and assembles the save request.
    private AlbumSaveRequest PrepareSaveRequest(
        TrackCollection collection,
        IReadOnlyList<TrackSaveSnapshot> snapshots,
        string name,
        string artist,
        uint year,
        string preSaveName,
        string preSaveArtist)
    {
        var album = collection as Models.Album;
        var nameOrArtistChanged = name != preSaveName || artist != preSaveArtist;
        var wantsMove = album is not null && (nameOrArtistChanged || editSession.FolderSyncPending);

        var fileCount = 0;
        if (wantsMove && stateLoader.ResolveAlbumDir(album!) is { } dir && Directory.Exists(dir))
        {
            fileCount = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Count();
        }

        var hasFolderMove = wantsMove && fileCount > 0;
        if (hasFolderMove && audioPlayService.PlayingTrackCollection?.CollectionId == album!.CollectionId)
        {
            audioPlayService.Stop();
        }

        return new AlbumSaveRequest(
            snapshots, name, artist, year, hasFolderMove, fileCount,
            album, editSession.ProposedAlbumSidecar, editSession.OriginalAlbumSidecar);
    }

    // Runs the save through the coordinator behind the progress dialog, then either surfaces a
    // concurrency conflict or finalises the session: apply any moved paths to the in-memory model, adopt
    // the written album sidecar, clear pending folder-sync, recapture track state, and reload each
    // track's saved sidecar.
    private async Task<AlbumSaveOutcome> RunCoordinatorSaveAsync(AlbumSaveRequest request)
    {
        conflict.Clear();
        AlbumSaveResult? saveResult = null;
        await dialogs.RunSaveAsync(request.HasFolderMove,
            async reporter => saveResult = await saveCoordinator.ExecuteAsync(reporter, request));

        if (saveResult?.Conflict == true)
        {
            // Another writer changed the album while it was open. The library was reloaded to their
            // version (OnAlbumUpdated refreshed the header), so leave the edit session dirty and warn the
            // user instead of recapturing state as if our write had won.
            conflict.RaiseReloaded();
            return AlbumSaveOutcome.Conflict;
        }

        // The coordinator persisted disk/DB truth and reports what a move changed; this is the single
        // place that writes those paths back to the in-memory model (shared with the grid). Must run
        // before the sidecar reload below, which resolves each track by its now-current FilePath.
        if (request.Album is { } movedAlbum && saveResult is { NewTrackPaths: { } movedPaths })
        {
            AlbumEditOperations.ApplyMovedPaths(movedAlbum, movedPaths, saveResult.NewDirectoryPath);
        }

        if (saveResult?.WrittenAlbumSidecar is not null)
        {
            editSession.OriginalAlbumSidecar = saveResult.WrittenAlbumSidecar;
            editSession.ProposedAlbumSidecar = null;
        }

        // Clear the pending-sync flag before the reload below: the reload sets ProposedSidecar = null,
        // which re-evaluates CanSave, so the flag must already be cleared or the Save button stays on.
        editSession.FolderSyncPending = false;

        editSession.RecaptureTrackState();

        await Task.WhenAll(host.Tracks.Select(async vm =>
        {
            await stateLoader.LoadTrackStatusAsync(vm);
            vm.ProposedSidecar = null;
        }));

        return AlbumSaveOutcome.Saved;
    }
}