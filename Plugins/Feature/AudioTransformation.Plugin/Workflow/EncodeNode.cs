// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using AudioTransformation.Plugin.Encoding;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging;

namespace AudioTransformation.Plugin.Workflow;

/// <summary>Identity for the encode node — its logical name + Workflows-tab display.</summary>
internal sealed class EncodeNodeIdentity() : NodeIdentity(
    "encode", new WorkflowNodeDisplay("Encode", "Encode the audio to the chosen format", "WaveSine"));

/// <summary>
///     Transcodes a set of audio files to an encoding profile (docs/workflow-engine-plan.md §12.3) — the shared
///     encode step for CD-rip (<c>db-store → rip → encode → …</c>) and for collection export (§12.6). Wraps the
///     shared <see cref="IAudioEncoder" />, one file at a time. Idempotent: a completed output is skipped on a
///     re-run, and each file is produced by encoding into a temp <c>.part</c> then an atomic rename, so a crash
///     never leaves a partial file looking complete.
/// </summary>
internal sealed class EncodeNode(
    IAudioEncoder audioEncoder,
    IEncodingProfileService encodingProfileService,
    ILogger<EncodeNode> logger) : WorkflowNode<EncodeNodeIdentity, EncodeNodeParameters>
{

    public override async Task<WorkflowOutcome> StartAsync(
        IWorkflowNodeContext context, CancellationToken cancellationToken)
    {
        var profile = (await encodingProfileService.GetAllAsync())
            .FirstOrDefault(p => p.Id == Parameters.ProfileId);
        if (profile is null)
        {
            logger.LogError("Encode workflow: profile {ProfileId} not found; faulting", Parameters.ProfileId);
            return WorkflowOutcome.Faulted;
        }

        var files = Parameters.Files;
        for (var i = 0; i < files.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var mapping = files[i];
            var name = Path.GetFileName(mapping.DestinationPath);

            // Already produced by a completed atomic publish → skip (idempotent re-run). The source is still
            // reclaimed: a workflow resuming past this node would otherwise leave the whole disc behind.
            if (File.Exists(mapping.DestinationPath))
            {
                ReclaimSource(mapping.SourcePath);
                context.ReportProgress(WorkflowNodeProgress.ForItems(i + 1, files.Length, name));
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(mapping.DestinationPath)!);
            var partPath = mapping.DestinationPath + WorkflowPartFile.Suffix;

            var fileIndex = i;
            var progress = new Progress<double>(fraction => context.ReportProgress(
                new WorkflowNodeProgress((fileIndex + fraction) / files.Length, fileIndex, files.Length, $"Encoding {name}")));

            await audioEncoder.EncodeAsync(mapping.SourcePath, partPath, profile, progress, cancellationToken);
            File.Move(partPath, mapping.DestinationPath, overwrite: true);

            // Only once the output is atomically in place: until the rename lands, the source is the only copy.
            ReclaimSource(mapping.SourcePath);

            context.ReportProgress(WorkflowNodeProgress.ForItems(i + 1, files.Length, name));
        }

        return WorkflowOutcome.Succeeded;
    }

    /// <summary>
    ///     Deletes a consumed source, if it is scratch. A CD rip stages a whole disc of uncompressed WAV in the
    ///     temp directory — commonly a tmpfs, so it is held in RAM until reboot — and this node is the last one
    ///     that needs it.
    ///     <para>
    ///         Two conditions, both required. The submitter must have asked (export must never delete, because
    ///         its sources are the user's library), <b>and</b> the file must actually live under the temp
    ///         directory. The second is an allowlist rather than a "not in a media pool" denylist on purpose: a
    ///         denylist would happily delete a file that is in neither a pool nor temp — someone's Downloads
    ///         folder — whereas nothing outside temp can ever be scratch.
    ///     </para>
    /// </summary>
    private void ReclaimSource(string sourcePath)
    {
        if (!Parameters.DeleteSourcesAfterEncode || !IsUnderTempDirectory(sourcePath))
        {
            return;
        }

        try
        {
            File.Delete(sourcePath); // no-op when already gone

            // The scratch folder is per-album, so it is litter once its last file goes. Only ever removed when
            // empty, so a directory holding anything we did not put there survives.
            var directory = Path.GetDirectoryName(sourcePath);
            if (directory is not null && IsUnderTempDirectory(directory) &&
                Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
            {
                Directory.Delete(directory);
            }
        }
        catch (Exception ex)
        {
            // Reclaiming space is housekeeping: failing to free it must not fail an encode that succeeded.
            logger.LogWarning(ex, "Encode workflow: could not reclaim scratch source '{Path}'", sourcePath);
        }
    }

    /// <summary>
    ///     Whether a path really sits inside the temp directory. Both sides are fully resolved first so neither
    ///     a relative segment nor a <c>..</c> can walk out of temp while still reading as a prefix of it, and
    ///     the separator is required so <c>/tmpfoo</c> cannot pass for <c>/tmp</c>.
    /// </summary>
    private static bool IsUnderTempDirectory(string path)
    {
        var temp = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
        var full = Path.GetFullPath(path);

        return full.StartsWith(temp + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }
}
