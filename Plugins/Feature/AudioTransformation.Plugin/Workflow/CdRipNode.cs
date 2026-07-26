// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using AudioTransformation.Plugin.CdRipper;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging;

namespace AudioTransformation.Plugin.Workflow;

/// <summary>
///     One track to lift off the disc: its CD track number, and the temp WAV to produce. The track's
///     <i>metadata</i> is deliberately absent — the node re-reads the TOC at run time (§7: rich inputs are
///     re-derived, parameters stay primitive), so a resumed rip cannot act on a stale title.
/// </summary>
internal sealed record CdRipTrackRequest(int Number, string DestinationWavPath);

/// <summary>
///     The rip node's template: which drive to read, and the tracks to lift off it. The WAV destinations are
///     computed once at submit time (there is no inter-node blackboard), so the <c>encode</c> node that follows
///     is handed the same paths as its sources.
/// </summary>
internal sealed record CdRipNodeParameters(string Device, ImmutableArray<CdRipTrackRequest> Tracks)
    : IWorkflowNodeParameters;

/// <summary>
///     Rips CD tracks to raw temp WAVs (docs/workflow-engine-plan.md §12.3) — the producer step of
///     <c>db-store → cd-rip → encode → write-tags</c>. Encoding is deliberately <i>not</i> here: it belongs to
///     the shared <c>encode</c> node, so the rip stays a pure read off the drive.
///     <para>
///         Idempotent: a WAV that already exists is skipped on a re-run, and each is ripped into a
///         <see cref="WorkflowPartFile.Suffix" /> temp then atomically renamed, so a crash never leaves a
///         truncated WAV that a resume would mistake for a finished one.
///     </para>
/// </summary>
internal sealed class CdRipNode(IDiscService discService, ILogger<CdRipNode> logger) : WorkflowNode<CdRipNodeParameters>
{
    public const string LogicalName = "cd-rip";

    public override async Task<WorkflowOutcome> StartAsync(
        IWorkflowNodeContext context, CancellationToken cancellationToken)
    {
        var disc = await discService.LoadDiscAsync(Parameters.Device, cancellationToken);
        if (disc is null)
        {
            // No readable disc in the drive — the user ejected it, or swapped it between queue and run.
            logger.LogError("CD rip: no disc in '{Device}'; faulting", Parameters.Device);
            return WorkflowOutcome.Faulted;
        }

        var requests = Parameters.Tracks;
        for (var i = 0; i < requests.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var request = requests[i];
            var name = Path.GetFileName(request.DestinationWavPath);

            // Produced by a completed atomic publish on an earlier attempt → skip (idempotent re-run).
            if (File.Exists(request.DestinationWavPath))
            {
                context.ReportProgress(WorkflowNodeProgress.ForItems(i + 1, requests.Length, name));
                continue;
            }

            var track = disc.Tracks.FirstOrDefault(t => t.Number == request.Number);
            if (track is null)
            {
                // The TOC does not contain the requested track — a different disc is in the drive.
                logger.LogError(
                    "CD rip: track {Number} is not on the disc in '{Device}'; faulting",
                    request.Number, Parameters.Device);
                return WorkflowOutcome.Faulted;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(request.DestinationWavPath)!);
            var partPath = request.DestinationWavPath + WorkflowPartFile.Suffix;

            var trackIndex = i;
            var progress = new Progress<double>(fraction => context.ReportProgress(
                new WorkflowNodeProgress(
                    (trackIndex + fraction) / requests.Length, trackIndex, requests.Length,
                    $"Ripping track {request.Number}")));

            await discService.RipTrackToWavAsync(track, Parameters.Device, partPath, progress, cancellationToken);
            File.Move(partPath, request.DestinationWavPath, overwrite: true);

            context.ReportProgress(WorkflowNodeProgress.ForItems(i + 1, requests.Length, name));
        }

        return WorkflowOutcome.Succeeded;
    }

    /// <summary>
    ///     Deletes the temp WAVs this rip produced. Unlike most nodes the output here is pure scratch — whole
    ///     CD's worth of uncompressed audio — and a faulted workflow will never consume it, so leaving it behind
    ///     would silently cost the user a gigabyte.
    /// </summary>
    public override ValueTask RollbackAsync(IWorkflowNodeContext context, CancellationToken cancellationToken)
    {
        foreach (var request in Parameters.Tracks)
        {
            TryDelete(request.DestinationWavPath);
            TryDelete(request.DestinationWavPath + WorkflowPartFile.Suffix);
        }

        return default;
    }

    private void TryDelete(string path)
    {
        try
        {
            File.Delete(path); // no-op when absent
        }
        catch (Exception ex)
        {
            // Rollback is best-effort cleanup: a scratch file we cannot remove must not mask the real fault.
            logger.LogWarning(ex, "CD rip rollback: could not delete temp WAV '{Path}'", path);
        }
    }
}