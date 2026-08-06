// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Workflow.Abstractions;

namespace Aurena.Workflow.Execution;

/// <summary>Identity for the engine's generic loudness-analysis node — its name (from the public params) + display.</summary>
internal sealed class AnalyseLoudnessNodeIdentity() : NodeIdentity(
    AnalyseLoudnessNodeParameters.NodeName,
    new WorkflowNodeDisplay("Analyse loudness", "Measure track and album loudness from the audio", "SpeakerHigh"));

/// <summary>
///     The domain-agnostic deep-loudness node for an explicit set of groups: a plugin (policy) enumerates which
///     tracks and groups them at submit time — a per-album action, the library sweep — and this node hands them
///     to the shared <see cref="LoudnessGroupMeasurer" />. The measurer owns the whole mechanism (per-group
///     commit, file-vs-PCM, concurrency); this node is just the submit-time-groups entry point.
///     <para>
///         Its sibling <see cref="PoolLoudnessAnalysisNode" /> is the run-time-groups entry point — it gathers
///         groups from the pools it is given as it executes — and both funnel into the same measurer.
///     </para>
/// </summary>
internal sealed class AnalyseLoudnessNode(LoudnessGroupMeasurer measurer)
    : WorkflowNode<AnalyseLoudnessNodeIdentity, AnalyseLoudnessNodeParameters>
{
    public override async Task<WorkflowOutcome> StartAsync(
        IWorkflowNodeContext context, CancellationToken cancellationToken)
    {
        await measurer.MeasureAsync(Parameters.Groups, context, cancellationToken);
        return WorkflowOutcome.Succeeded;
    }
}
