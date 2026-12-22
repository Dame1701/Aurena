// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;

namespace Albums.Plugin.Artwork;

/// <summary>
///     Template for the <c>artwork-scan</c> node. <see cref="PoolIds" /> scopes the sweep to a set of pools;
///     left empty (the default) it sweeps the whole library. The library scan's follow-on fills it with the
///     pools that run walked, so a partial scan only fetches art for what it scanned; the Album tab's manual
///     sweep leaves it empty for a full-library pass. Either way the node re-derives the albums still missing
///     artwork from the database at run time (§7) — within the given pools — which is what keeps <c>Start</c>
///     idempotent, so a retry or crash-recovery simply fetches whatever is still missing.
/// </summary>
internal sealed record ArtworkScanNodeParameters(ImmutableArray<MediaPoolId> PoolIds = default)
    : IWorkflowNodeParameters
{
    // Coerce a default (uninitialised) array to empty so the engine can serialise the parameters — a bare
    // `new ArtworkScanNodeParameters()` (the manual full-library sweep) would otherwise carry a null-backed
    // array that System.Text.Json throws on.
    public ImmutableArray<MediaPoolId> PoolIds { get; init; } = PoolIds.IsDefault ? [] : PoolIds;
}