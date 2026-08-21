// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Workflow.Abstractions;

namespace Albums.Plugin.Artwork;

/// <summary>Identity for the artwork-scan node — its logical name + Workflows-tab display.</summary>
internal sealed class ArtworkScanNodeIdentity() : NodeIdentity(
    "artwork-scan", new WorkflowNodeDisplay("Fetch artwork", "Download missing cover art for the library's albums", "Image"));

/// <summary>
///     Sweeps for albums that have no stored cover art and fetches it, as a recoverable workflow node, over the
///     pools named in <see cref="ArtworkScanNodeParameters.PoolIds" /> (or the whole library when that is
///     empty). It wraps the existing <see cref="IArtworkService.RetrieveAllArtwork" />, which re-derives the
///     missing set from the database and skips any album whose artwork file already exists — so the node's
///     <c>Start</c> is idempotent and a retry or crash-recovery only fetches what is still missing. Per-album
///     progress shows on the Workflows tab, and the sweep honours cancellation.
///     <para>
///         This is where the artwork sweep runs — the engine owns its execution, cancellation and recovery.
///         The Album tab only <i>observes</i> it (via the workflow status stream) and submits it; it no longer
///         runs the sweep itself.
///     </para>
/// </summary>
internal sealed class ArtworkScanNode(IArtworkService artworkService)
    : WorkflowNode<ArtworkScanNodeIdentity, ArtworkScanNodeParameters>
{

    public override async Task<WorkflowOutcome> StartAsync(
        IWorkflowNodeContext context, CancellationToken cancellationToken)
    {
        var progress = new Progress<ArtworkScanProgress>(p => context.ReportProgress(
            WorkflowNodeProgress.ForItems(p.Current, p.Total, $"Artwork — {p.Artist} — {p.AlbumName}")));

        await artworkService.RetrieveAllArtwork(Parameters.PoolIds, progress, cancellationToken);

        // RetrieveAllArtwork breaks its loop (rather than throwing) when cancelled, so surface the cancellation
        // as a clean Cancelled outcome instead of a false Succeeded.
        cancellationToken.ThrowIfCancellationRequested();
        return WorkflowOutcome.Succeeded;
    }
}