// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Album.Plugin.Albums;
using Album.Plugin.Events;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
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

// The metadata editor's save. Commits the location-independent metadata synchronously (§9.1) through the
// coordinator, then — when a rename means the on-disk folder must move — enqueues a durable, recoverable
// relocation workflow (§12.2) rather than moving files inline. The view model keeps only the command wiring
// and the bound Conflict/FolderSyncRequired state.
internal sealed class AlbumSaveWorkflow(
    IAlbumEditorHost host,
    TrackEditSession editSession,
    AlbumSaveConflictGate conflict,
    IEditorDialogs dialogs,
    EditorStateLoader stateLoader,
    IAlbumSaveCoordinator saveCoordinator,
    IAudioPlayService audioPlayService,
    IMediaPoolService mediaPoolService,
    IWorkflowEngine workflowEngine,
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

        var relocation = PrepareRelocation(collection, name, artist, preSaveName, preSaveArtist);
        var request = new AlbumSaveRequest(
            snapshots, name, artist, parsedYear,
            collection as Models.Album, editSession.ProposedAlbumSidecar, editSession.OriginalAlbumSidecar);

        var outcome = await RunCoordinatorSaveAsync(request);

        // Persist-then-run: the metadata is committed, so the file consequence (move the folder to match the
        // new name) is handed off as a recoverable workflow (§12.2). A conflict left nothing saved, so skip it.
        if (outcome == AlbumSaveOutcome.Saved && relocation is not null)
        {
            await SubmitRelocationAsync(relocation);
        }

        return outcome;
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

    // Decides whether the album folder must move (name/artist changed, or a sync was explicitly requested, and
    // there are files to move) and, if so, captures what the relocation workflow needs. Stops playback of the
    // moving album because the workflow's cleanup step deletes the old folder.
    private RelocationPlan? PrepareRelocation(
        TrackCollection collection, string name, string artist, string preSaveName, string preSaveArtist)
    {
        if (collection is not Models.Album album)
        {
            return null;
        }

        var nameOrArtistChanged = name != preSaveName || artist != preSaveArtist;
        if (!nameOrArtistChanged && !editSession.FolderSyncPending)
        {
            return null;
        }

        var oldDir = stateLoader.ResolveAlbumDir(album);
        if (oldDir is null || !Directory.Exists(oldDir)
                           || !Directory.EnumerateFiles(oldDir, "*", SearchOption.AllDirectories).Any()
                           || mediaPoolService.GetById(album.MediaPoolId) is not { } pool)
        {
            return null;
        }

        if (audioPlayService.PlayingTrackCollection?.CollectionId == album.CollectionId)
        {
            audioPlayService.Stop();
        }

        return new RelocationPlan(album.Id, album.MediaPoolId, oldDir, pool.RootPath, name, artist, nameOrArtistChanged);
    }

    // Builds and submits the relocation workflow. The target folder is computed once here (not per node) so the
    // copy node creating it can't make a later ResolveNameConflict pick a different name. Exclusive on the
    // album so no other relocation of it overlaps (§9); write-tags leads only when a rename changed the tags.
    private async Task SubmitRelocationAsync(RelocationPlan plan)
    {
        var newDir = AlbumFolderSyncService.ComputeNewAlbumDirectory(
            plan.PoolRoot, plan.OldDirAbs, plan.NewArtist, plan.NewName);
        if (newDir is null)
        {
            return;
        }

        var targetDirRelative = mediaPoolService.ToRelative(plan.MediaPoolId, newDir);
        var oldDirRelative = mediaPoolService.ToRelative(plan.MediaPoolId, plan.OldDirAbs);

        var nodes = new List<WorkflowNodeDefinition>();
        if (plan.NameOrArtistChanged)
        {
            nodes.Add(new WorkflowNodeDefinition(
                WriteTagsNode.LogicalName, new WriteTagsNodeParameters(plan.AlbumId)));
        }

        nodes.Add(new WorkflowNodeDefinition(
            FileCopyNodeParameters.NodeName,
            new FileCopyNodeParameters(
                AlbumRelocateDescriptorProvider.DescriptorKey,
                JsonSerializer.Serialize(new AlbumRelocatePayload(plan.AlbumId, targetDirRelative)))));
        nodes.Add(new WorkflowNodeDefinition(
            AlbumPointerFlipNode.LogicalName, new AlbumPointerFlipNodeParameters(plan.AlbumId, targetDirRelative)));
        nodes.Add(new WorkflowNodeDefinition(
            AlbumCleanupNode.LogicalName, new AlbumCleanupNodeParameters(plan.MediaPoolId, oldDirRelative)));

        await workflowEngine.SubmitAsync(new WorkflowDefinition(
            $"Relocate — {plan.NewName}",
            [.. nodes],
            new WorkflowResourceKey(plan.AlbumId.ToString())));
    }

    // Runs the metadata save through the coordinator, then either surfaces a concurrency conflict or finalises
    // the session: adopt the written album sidecar, clear pending folder-sync, recapture track state, and
    // reload each track's saved sidecar. The commit is a fast local write with no progress UI — the slow file
    // move is the separate relocation workflow, tracked in the Workflows hub.
    private async Task<AlbumSaveOutcome> RunCoordinatorSaveAsync(AlbumSaveRequest request)
    {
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
            await dialogs.AlertAsync("Save Failed", $"The album could not be saved.\n\n{ex.Message}");
            return AlbumSaveOutcome.Aborted;
        }

        if (saveResult.Conflict)
        {
            // Another writer changed the album while it was open. The library was reloaded to their version
            // (OnAlbumUpdated refreshed the header), so leave the edit session dirty and warn the user instead
            // of recapturing state as if our write had won.
            conflict.RaiseReloaded();
            return AlbumSaveOutcome.Conflict;
        }

        if (saveResult.WrittenAlbumSidecar is not null)
        {
            editSession.OriginalAlbumSidecar = saveResult.WrittenAlbumSidecar;
            editSession.ProposedAlbumSidecar = null;
        }

        // Clear the pending-sync flag before the reload below: the reload sets ProposedSidecar = null, which
        // re-evaluates CanSave, so the flag must already be cleared or the Save button stays on.
        editSession.FolderSyncPending = false;

        editSession.RecaptureTrackState();

        await Task.WhenAll(host.Tracks.Select(async vm =>
        {
            await stateLoader.LoadTrackStatusAsync(vm);
            vm.ProposedSidecar = null;
        }));

        return AlbumSaveOutcome.Saved;
    }

    // What the relocation workflow needs, captured before the metadata save (which leaves the pointer on the
    // old folder). The target folder is derived at submission from NewName/NewArtist.
    private sealed record RelocationPlan(
        AlbumId AlbumId,
        MediaPoolId MediaPoolId,
        string OldDirAbs,
        string PoolRoot,
        string NewName,
        string NewArtist,
        bool NameOrArtistChanged);
}
