// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Workflow.Abstractions;

namespace Aurena.Workflow.Execution;

/// <summary>Identity for the pool-scoped loudness node — its name (from the public params) + display.</summary>
internal sealed class PoolLoudnessAnalysisNodeIdentity() : NodeIdentity(
    PoolLoudnessAnalysisNodeParameters.NodeName,
    new WorkflowNodeDisplay(
        "Analyse loudness", "Measure loudness for the scanned media pools", "SpeakerHigh"));

/// <summary>
///     The pool-scoped deep-loudness node — the follow-on the Scan tab appends when the user ticks "Deep
///     loudness" on a pool. Where <see cref="AnalyseLoudnessNode" /> takes groups fixed at submit, this one
///     gathers them <b>as it runs</b>, after the scan it follows has reconciled the pools: it asks every
///     registered <see cref="ILoudnessGroupSource" /> for its groups in those pools and measures them all via the
///     shared <see cref="LoudnessGroupMeasurer" />. Deferring enumeration to run time is what lets a
///     freshly-scanned pool be analysed in the same workflow (its tracks aren't in the database yet at submit) —
///     the same reason the artwork sweep re-derives its set at run time.
///     <para>
///         The node names no domain concept: the sources contribute generic groups, and a pool with no source
///         contributing (or nothing left to deep-analyse) simply yields none. Every group still commits as its own
///         resume checkpoint, so a cancelled scan keeps whatever finished.
///     </para>
/// </summary>
internal sealed class PoolLoudnessAnalysisNode(
    LoudnessGroupMeasurer measurer, IEnumerable<ILoudnessGroupSource> groupSources)
    : WorkflowNode<PoolLoudnessAnalysisNodeIdentity, PoolLoudnessAnalysisNodeParameters>
{
    public override async Task<WorkflowOutcome> StartAsync(
        IWorkflowNodeContext context, CancellationToken cancellationToken)
    {
        var pools = Parameters.Pools;
        var groups = new List<LoudnessAnalysisGroup>();
        var poolTrackTotal = 0;
        foreach (var source in groupSources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var set = await source.BuildGroupsAsync(pools, cancellationToken);
            groups.AddRange(set.Groups);
            poolTrackTotal += set.EligibleTrackTotal;
        }

        if (groups.Count > 0)
        {
            // Progress covers the whole pool, not just this run's remainder: the tracks already analysed on a
            // prior run (the pool's total minus what still needs doing) are counted from the start, so a resumed
            // analysis reads as an accurate whole-pool percentage. Groups re-measure a partially-done album or
            // module in full, so "remaining" is exactly this run's work and the offset is the rest.
            var remaining = groups.Sum(g => g.Tracks.Length);
            var alreadyDone = Math.Max(0, poolTrackTotal - remaining);
            await measurer.MeasureAsync(
                groups, context, cancellationToken, progressOffset: alreadyDone, progressTotal: poolTrackTotal);
        }

        return WorkflowOutcome.Succeeded;
    }
}
