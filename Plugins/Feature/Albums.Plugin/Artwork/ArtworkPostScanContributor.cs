// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.TypedIds;
using Aurena.Extensibility;
using Aurena.Workflow.Abstractions;

namespace Albums.Plugin.Artwork;

/// <summary>
///     Album's follow-on to the library scan: once the scan has reconciled the library against disk, sweep it
///     for albums with no stored cover art and fetch it (§12.4). Contributed rather than hardcoded into the
///     host's scan — the Scan tab never names artwork, and removing this plugin removes the sweep, not the
///     scan.
///     <para>
///         The node's parameters stay <c>internal</c> to this plugin: the contributor builds the definition
///         here, so the requester never constructs another plugin's node parameters (§17.1). It scopes the
///         sweep to the pools this run scanned — a partial scan must not fetch art for pools it never walked —
///         and the node re-derives the still-missing set within those pools at run time, so it stays idempotent
///         under retry / crash-recovery.
///     </para>
/// </summary>
internal sealed class ArtworkPostScanContributor : IPostScanContributor
{
    // The step id doubles as the persistence key for each pool's on/off choice and as the tag the sweep stamps
    // on its per-pool progress signal, so both must agree — one const owns it.
    public const string StepId = "artwork";

    // On by default (like the file scan): a pool the user has never chosen for fetches missing art. The toggle
    // shows on every pool while this plugin is loaded — a pool that turns out to hold no albums just makes the
    // sweep a no-op there, and its toggle never breathes (no album in that pool is ever fetched).
    public PostScanStepDescriptor Step { get; } = new(
        StepId, "Fetch missing cover art for this pool's albums after scanning", "Image", true);

    public ImmutableArray<WorkflowNodeDefinition> BuildPostScanNodes(ImmutableArray<MediaPoolId> enabledPoolIds) =>
        enabledPoolIds.IsDefaultOrEmpty
            ? []
            : [ArtworkScanNode.Definition(enabledPoolIds)];
}