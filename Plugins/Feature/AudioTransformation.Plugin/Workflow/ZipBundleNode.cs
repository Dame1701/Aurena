// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.IO.Compression;
using Aurena.Workflow.Abstractions;

namespace AudioTransformation.Plugin.Workflow;

/// <summary>Identity for the zip-bundle node — its logical name + Workflows-tab display.</summary>
internal sealed class ZipBundleNodeIdentity() : NodeIdentity(
    "zip-bundle",
    new WorkflowNodeDisplay("Bundle as .zip", "Bundle the exported files into a single .zip", "FileZip"));

/// <summary>
///     Bundles an export's produced files into a single <c>.zip</c> (docs/workflow-engine-plan.md §12.6) — the
///     one-file-to-hand-over convenience, written beside the loose files rather than in place of them. Runs last,
///     so the audio and any playlist already exist. Idempotent and always-resumable: it builds the archive in a
///     temp <c>.part</c> then renames it into place, so a crash never leaves a half-written zip looking complete,
///     and a completed archive is skipped on a re-run. IO failures propagate — an export destination is commonly
///     a removable or network drive, so a write blip is transient and the engine retries the node.
/// </summary>
internal sealed class ZipBundleNode
    : WorkflowNode<ZipBundleNodeIdentity, ZipBundleNodeParameters>
{
    public override async Task<WorkflowOutcome> StartAsync(
        IWorkflowNodeContext context, CancellationToken cancellationToken)
    {
        var path = Parameters.ZipFilePath;

        // A completed archive from an earlier run is left as-is — the same skip-what-is-done rule the encode
        // node follows, so a resumed export does not rebuild what already landed.
        if (File.Exists(path))
        {
            return WorkflowOutcome.Succeeded;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        var partPath = path + WorkflowPartFile.Suffix;
        // A .part from an aborted run is a dead stub — ZipArchive cannot append to it meaningfully, so start clean.
        File.Delete(partPath); // no-op when absent

        var entries = Parameters.Entries;

        // Compression is synchronous and can be lengthy for uncompressed WAV, so it runs off the scheduler thread
        // rather than blocking it. The archive handle is disposed before the rename, so the file is flushed and
        // closed when it publishes.
        await Task.Run(() =>
        {
            using var archive = ZipFile.Open(partPath, ZipArchiveMode.Create);
            for (var i = 0; i < entries.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var entry = entries[i];

                // Optimal, not a cheaper level: the only case bundling shrinks anything is uncompressed WAV, and
                // that is exactly where the effort pays off; already-compressed audio just stores near-instantly.
                archive.CreateEntryFromFile(entry.SourcePath, entry.EntryName, CompressionLevel.Optimal);

                context.ReportProgress(
                    WorkflowNodeProgress.ForItems(i + 1, entries.Length, Path.GetFileName(entry.EntryName)));
            }
        }, cancellationToken);

        File.Move(partPath, path, true);
        return WorkflowOutcome.Succeeded;
    }
}