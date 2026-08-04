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
/// <param name="Origin">
///     Who submitted this — an opaque, persisted attribution string, by convention the submitting tab's
///     <c>PluginName</c> ("Albums", "Scan"). It rides the status stream so a tab can recognise, and re-attach
///     to, <b>its own</b> work after a restart, which an in-memory <c>WorkflowId</c> cannot survive (§18).
///     Null means "unknown origin", which is a legitimate value: most workflows are watched only on the
///     Workflows tab and need no attribution.
///     <para>
///         <b>Attribution metadata only — never an admission, routing or scheduling input.</b> The moment the
///         scheduler reads this, policy has leaked into mechanism (§3, §6, §18.3). And it is <i>identity</i>,
///         not authority: it answers "is this mine to display", never "is it safe to act on this from here" —
///         that is a property of the workflow's shape, so a cancel gate stays shape-based.
///     </para>
/// </param>
public sealed record WorkflowDefinition(
    string Kind,
    ImmutableArray<WorkflowNodeDefinition> Nodes,
    WorkflowResourceKey? ExclusiveKey = null,
    string? Origin = null);

/// <summary>One node in a <see cref="WorkflowDefinition" />: which node to run, and its typed template.</summary>
/// <param name="LogicalName">The registry key the node is resolved by ("file-copy", "album-store", …).</param>
/// <param name="Parameters">The node's typed parameter template; the engine serialises it opaquely to persist.</param>
public sealed record WorkflowNodeDefinition(string LogicalName, IWorkflowNodeParameters Parameters);
