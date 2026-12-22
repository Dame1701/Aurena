// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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

    public void Register(
        string logicalName,
        WorkflowNodeDisplay display,
        bool resumesAfterRestart,
        Func<IServiceProvider, IWorkflowNode> factory)
    {
        ArgumentException.ThrowIfNullOrEmpty(logicalName);
        ArgumentNullException.ThrowIfNull(factory);

        if (!_registrations.TryAdd(logicalName, new Registration(display, resumesAfterRestart, factory)))
        {
            throw new InvalidOperationException($"A workflow node is already registered under '{logicalName}'.");
        }
    }

    /// <summary>
    ///     Whether an interrupted run of this node may be picked up again at launch (§19). Answered from the
    ///     node's <see cref="INonResumableAfterRestart" /> marker, recorded at discovery — so recovery can ask
    ///     without building the node, which is the point: a node that must not resume must not be constructed,
    ///     let alone started. An unregistered name (a removed plugin) answers <c>true</c>; resolving it fails a
    ///     moment later and the executor's existing path faults the workflow gracefully.
    /// </summary>
    public bool ResumesAfterRestart(string logicalName) =>
        !_registrations.TryGetValue(logicalName, out var registration) || registration.ResumesAfterRestart;

    private readonly record struct Registration(
        WorkflowNodeDisplay Display,
        bool ResumesAfterRestart,
        Func<IServiceProvider, IWorkflowNode> Factory);
}