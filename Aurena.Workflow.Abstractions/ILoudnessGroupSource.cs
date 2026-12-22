// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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
    ///     Which source's tracks this contributes — the loudness store's key for everything it produces, and how
    ///     the scope-scoped node picks the one source that owns a scope without knowing what any of them are.
    /// </summary>
    SourceId SourceId { get; }

    /// <summary>
    ///     The loudness-analysis work this source has in <paramref name="pools" />: the groups that still need
    ///     deep analysis, plus the total number of analysable tracks the pools hold. Called on the node's
    ///     execution thread. See <see cref="LoudnessGroupSet" /> for why the total is reported.
    /// </summary>
    Task<LoudnessGroupSet> BuildGroupsAsync(ImmutableArray<MediaPoolId> pools, CancellationToken cancellationToken);

    /// <summary>
    ///     The loudness-analysis work in one of this source's own collections — the album or retro collection a
    ///     context menu asked for, named by the opaque <see cref="LoudnessAnalysisScope.Key" /> only this source
    ///     interprets. Enumerated at run time like the pool overload, so a replay re-derives rather than trusting
    ///     a stale group list. A key that no longer resolves (the collection was deleted between submit and run)
    ///     yields <see cref="LoudnessGroupSet.Empty" /> — nothing to do, not a fault.
    /// </summary>
    Task<LoudnessGroupSet> BuildScopeGroupsAsync(LoudnessAnalysisScope scope, CancellationToken cancellationToken);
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