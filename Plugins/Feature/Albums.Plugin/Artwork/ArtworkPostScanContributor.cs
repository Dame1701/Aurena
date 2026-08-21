// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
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
    public ImmutableArray<WorkflowNodeDefinition> BuildPostScanNodes(ImmutableArray<MediaPoolId> scannedPoolIds) =>
        [new(ArtworkScanNode.LogicalName, new ArtworkScanNodeParameters(scannedPoolIds))];
}