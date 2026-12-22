// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;

namespace Aurena.Extensibility;

/// <summary>
///     How a plugin appends its own follow-on work to the end of the library scan workflow, without the scan
///     orchestrator (the host) ever naming that plugin's feature. The scan reconciles the library against disk;
///     a contributor's nodes then run in the same workflow — the album library, for one, sweeps for missing
///     cover art (docs/workflow-engine-plan.md §12.4).
///     <para>
///         <b>Contributed and discovered.</b> The host collects every registered contributor and appends their
///         nodes after the scan node; no contributor registered simply means no follow-on work. A plugin's
///         absence removes the follow-on, never the scan's correctness — and the host never hardcodes one
///         plugin's node (e.g. artwork) into the scan it owns.
///     </para>
///     <para>
///         The returned definitions are <b>built by the contributor</b>; their parameter types stay
///         <c>internal</c> to it — the requester asks for a contribution rather than constructing another
///         plugin's node parameters (§17.1/§17.3).
///     </para>
/// </summary>
public interface IPostScanContributor
{
    /// <summary>
    ///     The per-pool toggle the Scan tab renders for this follow-on — its stable id (the persistence key for
    ///     each pool's choice), label, icon and default-on. The host shows one toggle per contributor generically,
    ///     so it never names the feature; a plugin's absence removes the toggle along with the follow-on.
    /// </summary>
    PostScanStepDescriptor Step { get; }

    /// <summary>
    ///     The nodes to run after the scan reconciles the library, in execution order. Empty is a legitimate
    ///     answer (nothing to add this run). <paramref name="enabledPoolIds" /> is the pools this run enabled the
    ///     step for — the user's per-pool toggle — so a follow-on scopes itself to exactly those, never touching a
    ///     pool the user turned it off for (or, for artwork, one that turns out to hold no albums — the node's own
    ///     re-derivation makes that a no-op). The follow-on re-derives its set within those pools at run time,
    ///     which is what keeps it idempotent under retry / crash-recovery.
    /// </summary>
    ImmutableArray<WorkflowNodeDefinition> BuildPostScanNodes(ImmutableArray<MediaPoolId> enabledPoolIds);
}