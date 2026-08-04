// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;

namespace Aurena.Workflow.Abstractions;

/// <summary>
///     The base class node authors derive from. It pairs a node to two things the type system then makes
///     mandatory: its <typeparamref name="TIdentity" /> (the stable logical name + display, see
///     <see cref="NodeIdentity" />) and its <typeparamref name="TParameters" /> template. It owns the
///     (de)serialisation of its own template — the engine only ever hands it opaque JSON (§7). Read the typed
///     values through <see cref="Parameters" /> inside <see cref="StartAsync" />.
/// </summary>
/// <typeparam name="TIdentity">This node kind's identity — the single source of its logical name (defined beside it).</typeparam>
/// <typeparam name="TParameters">This node kind's immutable parameter template (defined in the owning plugin).</typeparam>
public abstract class WorkflowNode<TIdentity, TParameters> : IWorkflowNode, IParameterisedWorkflowNode
    where TIdentity : NodeIdentity, new()
    where TParameters : class, IWorkflowNodeParameters
{
    private TParameters? _parameters;

    /// <summary>
    ///     This node kind's stable logical name — its <typeparamref name="TIdentity" />'s value. The same string
    ///     the engine discovers and persists; reference it when building a <see cref="WorkflowNodeDefinition" />.
    /// </summary>
    public static string LogicalName { get; } = new TIdentity().Value;

    /// <summary>
    ///     This node's typed template, rehydrated by the engine before <see cref="StartAsync" />. Reading it
    ///     before binding is a programming error (the engine always binds first).
    /// </summary>
    protected TParameters Parameters =>
        _parameters ?? throw new InvalidOperationException(
            $"Parameters for '{GetType().Name}' have not been bound; the engine binds them before StartAsync.");

    void IParameterisedWorkflowNode.BindParameters(string parametersJson) =>
        _parameters = JsonSerializer.Deserialize<TParameters>(parametersJson)
                      ?? throw new InvalidOperationException(
                          $"'{parametersJson}' did not deserialise to {typeof(TParameters).Name}.");

    /// <inheritdoc />
    public abstract Task<WorkflowOutcome> StartAsync(IWorkflowNodeContext context, CancellationToken cancellationToken);

    /// <inheritdoc />
    /// <remarks>Most nodes are always-resumable and never need to undo anything; the default is a no-op.</remarks>
    public virtual ValueTask RollbackAsync(IWorkflowNodeContext context, CancellationToken cancellationToken) => default;

    /// <inheritdoc />
    public virtual WorkflowNodeProgress GetProgress() => WorkflowNodeProgress.None;
}
