// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Workflow.Abstractions;

namespace Albums.Plugin.Albums;

// Hands a planned relocation to the workflow engine. The graph is the relocation's own: it knows its nodes'
// order and parameters, so the editor that asks for it does not.
internal interface IAlbumRelocationSubmitter
{
    Task SubmitAsync(AlbumRelocationPlan plan);
}

internal sealed class AlbumRelocationSubmitter(
    IMediaPoolService mediaPoolService,
    IWorkflowEngine workflowEngine) : IAlbumRelocationSubmitter
{
    // The target folder is computed once here (not per node) so the copy node creating it can't make a later
    // ResolveNameConflict pick a different name. Exclusive on the album so no other relocation of it
    // overlaps (§9); write-tags leads only when a rename changed the tags.
    public async Task SubmitAsync(AlbumRelocationPlan plan)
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
            nodes.Add(WriteTagsNode.Definition(plan.AlbumId));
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
}
