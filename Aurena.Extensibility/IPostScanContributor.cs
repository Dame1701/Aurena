// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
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
    ///     The nodes to run after the scan reconciles the library, in execution order. Empty is a legitimate
    ///     answer (nothing to add this run). <paramref name="scannedPoolIds" /> is the pools this run walked —
    ///     the user's Scan-tab selection — so a follow-on scopes itself to what was actually scanned rather than
    ///     touching the whole library (a partial scan must not fetch artwork for pools it never walked). The
    ///     follow-on still re-derives its own set within those pools at run time, which is what keeps it
    ///     idempotent under retry / crash-recovery.
    /// </summary>
    ImmutableArray<WorkflowNodeDefinition> BuildPostScanNodes(ImmutableArray<MediaPoolId> scannedPoolIds);
}