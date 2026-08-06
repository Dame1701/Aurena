// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.TypedIds;

namespace Aurena.Workflow.Abstractions;

/// <summary>
///     How a plugin contributes the loudness-analysis groups for a set of media pools to the generic
///     pool-loudness node, without the engine naming the plugin's domain. The node (mechanism) asks every
///     registered source for its groups and measures them; each source (policy) decides which of its tracks in
///     those pools still need deep analysis and how they group — an album per cover, a module per file.
///     <para>
///         <b>Enumerated at run time.</b> The node calls this while it executes — after the library scan it
///         follows has reconciled the pools against disk — so a freshly-scanned pool's tracks are already in the
///         database and get analysed in the same workflow. The returned groups name no engine concept beyond the
///         generic <see cref="LoudnessAnalysisGroup" />, so the engine still learns nothing of albums or subsongs.
///     </para>
///     <para>
///         Optional and discovered: no source registered for a pool simply means nothing to analyse there — a
///         plugin's absence removes its contribution, never the node's correctness.
///     </para>
/// </summary>
public interface ILoudnessGroupSource
{
    /// <summary>
    ///     The loudness-analysis work this source has in <paramref name="pools" />: the groups that still need
    ///     deep analysis, plus the total number of analysable tracks the pools hold. Called on the node's
    ///     execution thread. See <see cref="LoudnessGroupSet" /> for why the total is reported.
    /// </summary>
    Task<LoudnessGroupSet> BuildGroupsAsync(
        ImmutableArray<MediaPoolId> pools, CancellationToken cancellationToken);
}

/// <summary>
///     What a source found to analyse in a set of pools: the <paramref name="Groups" /> that still need deep
///     analysis (empty when everything is already done), and <paramref name="EligibleTrackTotal" /> — every
///     analysable track the pools hold, done or not. The node reports progress against the eligible total, with
///     the already-done tracks (total minus the groups' tracks) counted from the start, so a resumed analysis
///     shows an accurate whole-pool percentage rather than counting only the remainder.
/// </summary>
public sealed record LoudnessGroupSet(ImmutableArray<LoudnessAnalysisGroup> Groups, int EligibleTrackTotal)
{
    public static readonly LoudnessGroupSet Empty = new([], 0);
}
