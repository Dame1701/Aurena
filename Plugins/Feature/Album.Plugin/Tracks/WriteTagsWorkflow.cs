// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Workflow.Abstractions;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Tracks;

// The editor's "write tags from sidecars" action. The album's metadata is already committed (the command is
// gated on no-pending-changes), so this only confirms, runs the optimistic conflict check, and hands a
// recoverable write-tags workflow to the engine. The file writing, per-file progress, retry and crash-recovery
// now live in WriteTagsNode, and progress shows on the Workflows tab instead of a modal dialog (§12.1) — so
// this class no longer writes tags or commits the DB itself.
internal sealed class WriteTagsWorkflow(
    IAlbumEditorHost host,
    AlbumSaveConflictGate conflict,
    IEditorDialogs dialogs,
    IWorkflowEngine engine)
{
    public async Task ExecuteAsync()
    {
        if (host.SelectedTrackCollection is not Models.Album album)
        {
            return;
        }

        var total = host.Tracks.Count;
        var withSidecarCount = host.Tracks.Count(vm => (vm.ProposedSidecar ?? vm.OriginalSidecar) is not null);

        var confirmed = await dialogs.ConfirmAsync(
            "Write Tags from Sidecars",
            $"This will overwrite file tags for {withSidecarCount} of {total} track{(total == 1 ? "" : "s")} " +
            "with the current sidecar data. It runs in the background — watch it on the Workflows tab. " +
            "This cannot be undone.",
            "Write Tags");
        if (!confirmed)
        {
            return;
        }

        // Optimistic gate before queuing any file work: another writer may have changed the album since the
        // editor loaded it (§12.1 keeps this check — it is not an exclusive lock).
        if (!await conflict.ConfirmNoConflictAsync(album))
        {
            return;
        }

        // Persist-then-run: the metadata is already committed, so all that remains is the file consequence,
        // handed off as a durable, recoverable workflow (§12.1).
        await engine.SubmitAsync(new WorkflowDefinition(
            $"Write tags — {album.Name}",
            [new WorkflowNodeDefinition(WriteTagsNode.LogicalName, new WriteTagsNodeParameters(album.Id))]));
    }
}
