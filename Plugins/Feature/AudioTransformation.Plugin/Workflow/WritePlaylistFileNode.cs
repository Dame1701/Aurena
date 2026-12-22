// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text;
using Aurena.Workflow.Abstractions;

namespace AudioTransformation.Plugin.Workflow;

/// <summary>Identity for the write-playlist node — its logical name + Workflows-tab display.</summary>
internal sealed class WritePlaylistFileNodeIdentity() : NodeIdentity(
    "write-playlist",
    new WorkflowNodeDisplay("Write playlist", "Write an .m3u8 playlist beside the exported files", "Playlist"));

/// <summary>
///     Writes the exported collection's <c>.m3u8</c> manifest (docs/workflow-engine-plan.md §12.6). It runs last
///     in an export, after the audio files are in place, so a player opening the folder finds a playlist whose
///     relative paths already resolve.
///     <para>
///         Idempotent and always-resumable: it publishes atomically (a temp <c>.part</c> then a rename), so a
///         crash never leaves a half-written playlist looking complete, and a re-run simply overwrites. IO
///         failures are left to propagate — the export destination is commonly a removable or network drive, so
///         a write blip is transient, and the engine retries the node (skipping the audio nodes it already
///         completed) rather than this faulting it outright.
///     </para>
/// </summary>
internal sealed class WritePlaylistFileNode
    : WorkflowNode<WritePlaylistFileNodeIdentity, WritePlaylistFileNodeParameters>
{
    public override async Task<WorkflowOutcome> StartAsync(
        IWorkflowNodeContext context, CancellationToken cancellationToken)
    {
        var path = Parameters.PlaylistFilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        var content = M3uPlaylistFormatter.Build(Parameters.Entries);
        var partPath = path + WorkflowPartFile.Suffix;

        // UTF-8 without a BOM — the ".m3u8" extension already declares the encoding, and a BOM trips some
        // players that read the first bytes literally.
        await File.WriteAllTextAsync(partPath, content, new UTF8Encoding(false), cancellationToken);
        File.Move(partPath, path, true);

        return WorkflowOutcome.Succeeded;
    }
}