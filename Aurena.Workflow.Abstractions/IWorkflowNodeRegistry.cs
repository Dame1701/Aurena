// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Workflow.Abstractions;

/// <summary>
///     Resolves nodes by <b>logical name</b> so a persisted workflow never stores an assembly-qualified type
///     (§7, §11). Each plugin registers its nodes ("file-copy", "album-store", …) → a factory at startup; the
///     engine rehydrates a persisted workflow's node names through here. A name whose plugin was removed
///     resolves to nothing, so recovery degrades to a graceful <see cref="WorkflowOutcome.Faulted" /> rather
///     than crashing on an <c>Assembly.Load</c>.
///     <para>
///         The factory takes an <see cref="IServiceProvider" /> (BCL, no DI-package dependency) so a node can be
///         built with its injected collaborators from the engine's execution scope.
///     </para>
/// </summary>
public interface IWorkflowNodeRegistry
{
    /// <summary>
    ///     Register a node factory under a stable logical name, along with how the node presents itself in the
    ///     Workflows tab. Throws if the name is already registered.
    /// </summary>
    void Register(string logicalName, WorkflowNodeDisplay display, Func<IServiceProvider, IWorkflowNode> factory);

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
