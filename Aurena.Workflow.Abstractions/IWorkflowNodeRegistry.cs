// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Workflow.Abstractions;

/// <summary>
///     Resolves nodes by <b>logical name</b> so a persisted workflow never stores an assembly-qualified type
///     (§7, §11). The engine populates it at boot by reflection (see the discovery step) — one entry per node
///     kind, keyed on its <see cref="NodeIdentity" />'s value — and rehydrates a persisted workflow's node names
///     through here. A name whose plugin was removed resolves to nothing, so recovery degrades to a graceful
///     <see cref="WorkflowOutcome.Faulted" /> rather than crashing on an <c>Assembly.Load</c>. This read-only
///     seam is all a consumer (e.g. the Workflows tab) ever needs; population lives inside the engine.
/// </summary>
public interface IWorkflowNodeRegistry
{
    /// <summary>
    ///     Build the node registered under <paramref name="logicalName" /> using <paramref name="services" />.
    ///     Returns <c>false</c> if no node is registered under that name (a removed plugin).
    /// </summary>
    bool TryResolve(string logicalName, IServiceProvider services, out IWorkflowNode node);

    /// <summary>
    ///     The presentation declared for <paramref name="logicalName" />, for the Workflows tab's node diagram.
    ///     Separate from <see cref="TryResolve" /> because the UI must not build a node — construction belongs
    ///     to the executor's per-workflow scope. Returns <c>false</c> for an unregistered name (a removed
    ///     plugin), which the caller renders via <see cref="WorkflowNodeDisplay.Unknown" />.
    /// </summary>
    bool TryGetDisplay(string logicalName, out WorkflowNodeDisplay display);
}