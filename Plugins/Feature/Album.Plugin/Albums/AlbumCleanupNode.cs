// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Workflow.Abstractions;

namespace Album.Plugin.Albums;

/// <summary>Identity for the album-cleanup node — its logical name + Workflows-tab display.</summary>
internal sealed class AlbumCleanupNodeIdentity() : NodeIdentity(
    "album-cleanup", new WorkflowNodeDisplay("Clean up", "Remove the album's old folder once the move has landed", "Broom"));

/// <summary>
///     The relocation's final, best-effort step (§12.2): remove the old folder now the copy and pointer-flip
///     have moved the album. It reuses <see cref="IAlbumFolderSyncService.QueueFolderDeletionAsync" />, which
///     queues the delete for durable retry and tidies any now-empty ancestor folders — so this always reports
///     <c>Succeeded</c> and never blocks the workflow on a transient lock.
/// </summary>
internal sealed class AlbumCleanupNode(
    IMediaPoolService mediaPoolService,
    IAlbumFolderSyncService folderSyncService) : WorkflowNode<AlbumCleanupNodeIdentity, AlbumCleanupNodeParameters>
{

    public override async Task<WorkflowOutcome> StartAsync(
        IWorkflowNodeContext context, CancellationToken cancellationToken)
    {
        if (mediaPoolService.GetById(Parameters.MediaPoolId) is not { } pool)
        {
            return WorkflowOutcome.Succeeded;
        }

        var oldDir = mediaPoolService.Resolve(Parameters.MediaPoolId, Parameters.OldDirRelative);
        await folderSyncService.QueueFolderDeletionAsync(oldDir, pool.RootPath);
        return WorkflowOutcome.Succeeded;
    }
}
