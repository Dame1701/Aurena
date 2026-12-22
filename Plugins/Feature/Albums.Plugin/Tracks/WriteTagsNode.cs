// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Metadata;
using Aurena.Core;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tracks;

/// <summary>Identity for the write-tags node — its logical name + Workflows-tab display.</summary>
internal sealed class WriteTagsNodeIdentity() : NodeIdentity(
    "write-tags", new WorkflowNodeDisplay("Write tags", "Write the album's metadata into its audio files", "TagSimple"));

/// <summary>
///     Propagates an album's saved sidecar metadata into its audio-file tags, as a recoverable workflow node
///     (docs/workflow-engine-plan.md §12.1). The album's metadata is already committed when this runs (the
///     editor's Write Tags action is gated on no-pending-changes), so the node re-derives its file set and each
///     file's sidecar from disk — never from the editor — which makes <c>Start</c> idempotent: a crash or retry
///     simply re-stamps the tags, which is harmless. It wraps the existing per-file writer
///     (<see cref="ISidecarTagWriter" />); the engine replaces only the old modal orchestration.
/// </summary>
internal sealed class WriteTagsNode(
    IAlbumReader albumRepository,
    IMediaPoolService mediaPoolService,
    ISidecarService sidecarService,
    ISidecarTagWriter tagWriter,
    ILogger<WriteTagsNode> logger) : WorkflowNode<WriteTagsNodeIdentity, WriteTagsNodeParameters>
{
    // The definition that queues this node for an album, so callers need not spell out the name and parameters.
    internal static WorkflowNodeDefinition Definition(AlbumId albumId)
        => new(LogicalName, new WriteTagsNodeParameters(albumId));

    public override async Task<WorkflowOutcome> StartAsync(
        IWorkflowNodeContext context, CancellationToken cancellationToken)
    {
        var album = await albumRepository.GetAlbumByIdReadOnlyAsync(Parameters.AlbumId);
        if (album is null)
        {
            // The album was deleted since the workflow was queued — nothing to propagate, and it will never
            // reappear, so fault rather than retry forever.
            logger.LogError("Write-tags workflow: album {AlbumId} not found; faulting", Parameters.AlbumId);
            return WorkflowOutcome.Faulted;
        }

        var albumDir = mediaPoolService.Resolve(album.MediaPoolId, album.DirectoryPath);
        var albumSidecar = await sidecarService.ReadAlbumAsync(albumDir);

        // Tracks live directly in the album directory (as AlbumFolderSyncService / AlbumTagWriter both assume),
        // so an absolute path is the album dir plus the track's file name; the sidecar is read back from disk.
        var workItems = new List<(string AbsPath, string TrackName, TrackSidecar? Sidecar)>(album.Tracks.Count);
        foreach (var track in album.Tracks)
        {
            var absPath = Path.Combine(albumDir, Path.GetFileName(track.FilePath));
            workItems.Add((absPath, track.Name, await sidecarService.ReadAsync(absPath)));
        }

        var total = workItems.Count;
        var progress = new Progress<(int Current, string TrackName)>(p =>
            context.ReportProgress(WorkflowNodeProgress.ForItems(p.Current, total, $"Writing tags — {p.TrackName}")));

        await tagWriter.WriteTagsFromSidecarsAsync(workItems, albumSidecar, progress, cancellationToken);
        return WorkflowOutcome.Succeeded;
    }
}