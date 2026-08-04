// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Workflow.Abstractions;

namespace Album.Plugin.Artwork;

/// <summary>
///     Template for the <c>artwork-scan</c> node. It carries nothing: the sweep is library-wide and re-derives
///     the albums still missing artwork from the database at run time (§7), which is what keeps the node's
///     <c>Start</c> idempotent — a retry or crash-recovery simply fetches whatever is still missing. (A pool
///     filter could be added here later, e.g. when the library scan becomes a workflow with this as its
///     follow-on node.)
/// </summary>
internal sealed record ArtworkScanNodeParameters : IWorkflowNodeParameters;
