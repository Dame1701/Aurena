// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;

namespace Aurena.Workflow.Abstractions;

/// <summary>
///     A workflow built in code by the initiating consumer (§13), ready to submit: an ordered, linear list of
///     node specs plus its admission class. The engine persists this (serialising each node's template) and
///     runs it. Immutable, like every value that crosses the engine boundary. Lives in the abstractions so a
///     plugin can build one without referencing the engine (§6).
/// </summary>
/// <param name="Kind">A short human-readable label for the UI/logs ("Write tags — Abbey Road").</param>
/// <param name="Nodes">The nodes, in execution order. Each runs only if the previous succeeded.</param>
/// <param name="ExclusiveKey">
///     When set, the workflow is exclusive on this resource (scan, relocation — §9): no other workflow naming
///     the same key runs while it is in flight. Null = safe-to-overlap (the default).
/// </param>
public sealed record WorkflowDefinition(
    string Kind,
    ImmutableArray<WorkflowNodeDefinition> Nodes,
    WorkflowResourceKey? ExclusiveKey = null);

/// <summary>One node in a <see cref="WorkflowDefinition" />: which node to run, and its typed template.</summary>
/// <param name="LogicalName">The registry key the node is resolved by ("file-copy", "album-store", …).</param>
/// <param name="Parameters">The node's typed parameter template; the engine serialises it opaquely to persist.</param>
public sealed record WorkflowNodeDefinition(string LogicalName, IWorkflowNodeParameters Parameters);
