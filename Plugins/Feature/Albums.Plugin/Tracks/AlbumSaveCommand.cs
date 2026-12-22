// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using Albums.Plugin.Albums;
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.UI.Common;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tracks;

internal enum AlbumSaveOutcome
{
    // Nothing was written — no collection selected, or a pre-save gate was declined.
    Aborted,

    // The edit was persisted.
    Saved,

    // Another writer changed the album during the edit; nothing was applied and the user was notified.
    Conflict
}

// The metadata editor's save. Commits the location-independent metadata synchronously (§9.1) through the
// coordinator, then — when a rename means the on-disk folder must move — enqueues a durable, recoverable
// relocation workflow (§12.2) rather than moving files inline. The view model keeps only the command wiring
// and the bound Conflict/FolderSyncRequired state.
internal sealed class AlbumSaveCommand(
    IEditorDialogs dialogs,
    EditorStateLoader stateLoader,
    IAlbumSaveCoordinator saveCoordinator,
    IAudioPlayService audioPlayService,
    AlbumRelocationPlanner relocationPlanner,
    IAlbumRelocationSubmitter relocationSubmitter)
{
    public async Task<AlbumSaveOutcome> ExecuteAsync(EditorContext editor)
    {
        var (host, editSession, _) = editor;
        var collection = host.SelectedTrackCollection;
        if (collection is null)
        {
            return AlbumSaveOutcome.Aborted;
        }

        var name = editSession.EditCollectionName;
        var artist = editSession.EditCollectionArtist;

        // Decided once, from the session's pre-save originals: it drives both the missing-folder warning and
        // the relocation that follows the save.
        var relocation = collection is Models.Album album
            ? await relocationPlanner.AssessAsync(
                album, name, artist, editSession.OriginalName, editSession.OriginalArtist,
                editSession.FolderSyncPending)
            : AlbumRelocationAssessment.NotWanted;

        if (!await ConfirmSaveAsync(editor, collection, relocation))
        {
            return AlbumSaveOutcome.Aborted;
        }

        host.ApplyEditedOrder();

        var parsedYear = uint.TryParse(editSession.EditCollectionYear, out var yr)
            ? yr
            : (collection as Models.Album)?.Year ?? 0;

        // Snapshot the edits. Nothing is applied to the model or the session until the save has landed: a
        // conflict or failure must leave the edit open and dirty, with the model still matching the database.
        var snapshots = TrackSaveSnapshot.FromTracks(host.Tracks);
        var request = new AlbumSaveRequest(
            snapshots, name, artist, parsedYear,
            (collection as Models.Album)?.Id, (collection as Models.Album)?.Version ?? Guid.Empty,
            editSession.ProposedAlbumSidecar, editSession.OriginalAlbumSidecar);

        var outcome = await RunCoordinatorSaveAsync(editor, request, collection, name, artist, parsedYear);

        // Persist-then-run: the metadata is committed, so the file consequence (move the folder to match the
        // new name) is handed off as a recoverable workflow (§12.2). A conflict left nothing saved, so skip it.
        if (outcome == AlbumSaveOutcome.Saved && relocation.Plan is { } plan)
        {
            // The relocation's cleanup step deletes the old folder, so the album can no longer be playing.
            audioPlayService.StopIfPlaying(collection);
            await relocationSubmitter.SubmitAsync(plan);
        }

        return outcome;
    }

    // The pre-save gates: warn about unreviewed sidecar changes, warn when the album's folder is missing
    // (so a rename can't move the files), then surface a concurrent edit before anything is written.
    // Returns false to abort the save.
    private async Task<bool> ConfirmSaveAsync(
        EditorContext editor, TrackCollection collection, AlbumRelocationAssessment relocation)
    {
        var (host, _, conflict) = editor;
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
        if (relocation is { FolderMoveWanted: true, FolderMissing: true } && !await dialogs.ConfirmAsync(
                "Album Folder Not Found",
                $"The album's folder could not be found:\n{relocation.AlbumDir}\n\nIts files cannot be moved, but the library and metadata will still be updated. Continue?",
                "Update Anyway"))
        {
            return false;
        }

        // Conflict gate BEFORE any sidecar/file writes, so a concurrent change is surfaced while nothing
        // has been overwritten yet.
        return await conflict.ConfirmNoConflictAsync(album);
    }

    // Runs the metadata save through the coordinator. Only once it has landed are the edits mirrored onto the
    // in-memory model and the session rebaselined: adopt the written album sidecar, clear pending
    // folder-sync, recapture track state, and reload each track's saved sidecar. (The commit itself publishes
    // the AlbumUpdatedEvent.) The commit is a fast local write with no progress UI — the slow file move is
    // the separate relocation workflow, tracked in the Workflows hub.
    private async Task<AlbumSaveOutcome> RunCoordinatorSaveAsync(
        EditorContext editor, AlbumSaveRequest request, TrackCollection collection, string name, string artist, uint year)
    {
        var (host, editSession, conflict) = editor;
        conflict.Clear();
        AlbumSaveResult saveResult;
        try
        {
            saveResult = await saveCoordinator.ExecuteAsync(request);
        }
        catch (Exception ex)
        {
            // A metadata write is local IO, so a failure is exceptional; surface it rather than swallowing it,
            // and report Aborted so no relocation is enqueued against a save that did not land.
            await dialogs.AlertAsync("Save Failed", $"The album could not be saved.\n\n{FriendlyError.Describe(ex)}");
            return AlbumSaveOutcome.Aborted;
        }

        if (saveResult.Status == AlbumSaveStatus.Failed)
        {
            await dialogs.AlertAsync("Save Failed", "The album could not be saved. Your edits are still open.");
            return AlbumSaveOutcome.Aborted;
        }

        if (saveResult.Status == AlbumSaveStatus.Conflict)
        {
            // Another writer changed the album while it was open. The library was reloaded to their version
            // (OnAlbumUpdated refreshed the header), so leave the edit session dirty and warn the user instead
            // of recapturing state as if our write had won.
            conflict.RaiseReloaded();
            return AlbumSaveOutcome.Conflict;
        }

        if (collection is Models.Album album)
        {
            album.Retitle(name, artist, year);
        }

        foreach (var row in host.Tracks)
        {
            row.ApplyEditToTrack();
        }

        host.RefreshAfterSave();
        editSession.Rebaseline(
            name, artist, year > 0 ? year.ToString() : string.Empty, saveResult.WrittenAlbumSidecar);

        await Task.WhenAll(host.Tracks.Select(stateLoader.LoadTrackStatusAsync));

        return AlbumSaveOutcome.Saved;
    }
}
