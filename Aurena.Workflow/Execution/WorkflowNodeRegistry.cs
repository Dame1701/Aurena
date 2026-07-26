// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Workflow.Abstractions;

namespace Aurena.Workflow.Execution;

/// <summary>
///     The logical-name → factory registry (§7). A singleton every plugin writes its node factories into at
///     startup; the executor resolves persisted node names through it. A name whose plugin was removed simply
///     fails to resolve, so recovery degrades to a graceful Faulted instead of an Assembly.Load crash.
/// </summary>
internal sealed class WorkflowNodeRegistry : IWorkflowNodeRegistry
{
    private readonly Dictionary<string, Registration> _registrations = new(StringComparer.Ordinal);

    public void Register(string logicalName, WorkflowNodeDisplay display, Func<IServiceProvider, IWorkflowNode> factory)
    {
        ArgumentException.ThrowIfNullOrEmpty(logicalName);
        ArgumentNullException.ThrowIfNull(factory);

        if (!_registrations.TryAdd(logicalName, new Registration(display, factory)))
        {
            throw new InvalidOperationException($"A workflow node is already registered under '{logicalName}'.");
        }
    }

    public bool TryResolve(string logicalName, IServiceProvider services, out IWorkflowNode node)
    {
        if (_registrations.TryGetValue(logicalName, out var registration))
        {
            node = registration.Factory(services);
            return true;
        }

        node = null!;
        return false;
    }

    public bool TryGetDisplay(string logicalName, out WorkflowNodeDisplay display)
    {
        if (_registrations.TryGetValue(logicalName, out var registration))
        {
            display = registration.Display;
            return true;
        }

        display = default;
        return false;
    }

    private readonly record struct Registration(
        WorkflowNodeDisplay Display,
        Func<IServiceProvider, IWorkflowNode> Factory);
}
