// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;

namespace Aurena.UI;

/// <summary>
///     Template for the <c>scan-pool</c> node: the pools this scan run should walk (the user's Scan-tab
///     selection). The node hands them to the <see cref="IMediaScanCoordinator" />, whose single walk feeds
///     every scan consumer — so one node scans the whole selection, not one node per pool.
///     <para>
///         Public, and carrying the logical name as a <c>const</c>, because the host builds and submits this
///         node across the assembly boundary — the same visibility asymmetry the engine's own
///         <c>FileCopyNodeParameters</c> uses (the node and its identity stay internal; only what a
///         cross-assembly submitter must name is public).
///     </para>
/// </summary>
public sealed record ScanPoolNodeParameters(ImmutableArray<MediaPoolId> PoolIds) : IWorkflowNodeParameters
{
    public const string NodeName = "scan-pool";
}