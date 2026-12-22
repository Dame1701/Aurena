// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Workflow.Abstractions;

namespace Aurena.Workflow.Execution;

/// <summary>Identity for the scope-scoped loudness node — its name (from the public params) + display.</summary>
internal sealed class ScopedLoudnessAnalysisNodeIdentity() : NodeIdentity(
    ScopedLoudnessAnalysisNodeParameters.NodeName,
    new WorkflowNodeDisplay(
        "Analyse loudness", "Measure loudness for one collection", "SpeakerHigh"));

/// <summary>
///     The collection-scoped deep-loudness node — what a context-menu "Analyse loudness" submits, where its
///     sibling <see cref="PoolLoudnessAnalysisNode" /> covers whole pools after a scan. Both gather groups at run
///     time and funnel into the same <see cref="LoudnessGroupMeasurer" />; this one asks a single source (the one
///     owning the parameters' source id) for one scope's groups rather than asking every source for whole pools.
///     <para>
///         The node still names no domain concept: it compares source ids and passes an opaque scope key through,
///         so which collection this is stays entirely the contributing plugin's business. A source id no source
///         claims — the plugin that owned it is not installed — succeeds having done nothing, the same way an
///         absent contributor removes functionality without breaking correctness.
///     </para>
///     <para>
///         Progress runs over this scope alone (no resume offset): the whole point of the action is this one
///         collection, so 3-of-12 means three of its twelve tracks, not a percentage of some larger pool.
///     </para>
///     <para>
///         It brackets the work with <see cref="ScopedLoudnessAnalysisStartedEvent" /> and
///         <see cref="ScopedLoudnessAnalysisCompletedEvent" />, both carrying the same opaque (source, scope)
///         pair it was given — the started one adding this workflow's id, so the collection's own view can
///         follow its progress on the status stream and acknowledge it when it lands. A cancelled or faulted
///         run announces its start but never its completion.
///     </para>
/// </summary>
internal sealed class ScopedLoudnessAnalysisNode(
    LoudnessGroupMeasurer measurer,
    IEnumerable<ILoudnessGroupSource> groupSources,
    IMemoryMessageBus messageBus)
    : WorkflowNode<ScopedLoudnessAnalysisNodeIdentity, ScopedLoudnessAnalysisNodeParameters>
{
    public override async Task<WorkflowOutcome> StartAsync(
        IWorkflowNodeContext context, CancellationToken cancellationToken)
    {
        // Announce the run before any work, carrying the workflow id alongside the scope: the status stream
        // that follows identifies workflows by id and knows nothing of collections, so this is what lets the
        // collection's own view recognise the progress as its own.
        messageBus.Publish(new ScopedLoudnessAnalysisStartedEvent(
            Parameters.SourceId, Parameters.ScopeKey, context.WorkflowId));

        if (groupSources.FirstOrDefault(s => s.SourceId == Parameters.SourceId) is { } source)
        {
            var set = await source.BuildScopeGroupsAsync(
                new LoudnessAnalysisScope(Parameters.ScopeKey, Parameters.Force), cancellationToken);

            if (set.Groups.Length > 0)
            {
                await measurer.MeasureAsync(set.Groups, context, cancellationToken);
            }
        }

        // Announce the finished run, measured or not — the submitter's "your request is done" signal. A source
        // id nobody claims still reports: the workflow did complete, and no subscriber is listening anyway.
        messageBus.Publish(new ScopedLoudnessAnalysisCompletedEvent(Parameters.SourceId, Parameters.ScopeKey));

        return WorkflowOutcome.Succeeded;
    }
}