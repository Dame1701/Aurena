// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Workflow.Abstractions;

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