// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Workflow.Abstractions;

/// <summary>
///     The scope-scoped loudness node's template: one collection's worth of deep analysis, requested from a
///     context menu rather than a scan. <paramref name="SourceId" /> selects which registered
///     <see cref="ILoudnessGroupSource" /> owns the scope (an album source, a retro source); the engine only
///     compares it, never interprets it. <paramref name="ScopeKey" /> is that source's own opaque handle for the
///     collection — an album id, a retro collection id — carried as a string so no domain type crosses the
///     boundary, and re-derived into groups when the node runs (never a serialised track graph, per
///     <c>WorkflowNodeRecord</c>). <paramref name="Force" /> re-measures tracks a previous run already
///     deep-analysed, which is what an explicit "analyse this album" asks for; the pool sweep leaves it false
///     and resumes.
/// </summary>
public sealed record ScopedLoudnessAnalysisNodeParameters(SourceId SourceId, string ScopeKey, bool Force = false)
    : IWorkflowNodeParameters
{
    /// <summary>The logical name the engine registers the scope-scoped loudness-analysis node under.</summary>
    public const string NodeName = "analyse-scoped-loudness";
}

/// <summary>
///     What one source is being asked to analyse: its own opaque <paramref name="Key" /> for the collection, and
///     whether to re-measure what is already deep-analysed. The unpacked half of
///     <see cref="ScopedLoudnessAnalysisNodeParameters" /> — the source id has already selected the source by the
///     time this reaches it, so it carries only what the source itself has to interpret.
/// </summary>
public sealed record LoudnessAnalysisScope(string Key, bool Force);