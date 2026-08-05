// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

/// <summary>
///     A deeply-immutable snapshot of one workflow's state, carried on <see cref="WorkflowStatusChangedEvent" />
///     for the read-only Workflows tab (docs/workflow-engine-plan.md §12.5). It carries only IDs, primitives,
///     enums and an <see cref="ImmutableArray{T}" /> of strings — never a live engine entity — so it is safe to
///     hand across the bus lane onto the UI thread. Progress is advisory (§7): displayed, never persisted, and
///     re-derived on resume.
/// </summary>
/// <param name="Id">The workflow's identity; the tab upserts its row by this.</param>
/// <param name="Kind">A short human-readable label ("Write tags — Abbey Road").</param>
/// <param name="Origin">
///     Who submitted the workflow (by convention the submitting tab's <c>PluginName</c>), or null for an
///     unknown origin. Carried so a tab can recognise its own work in a stream that reports everyone's —
///     including after a restart, where recovery re-emits a workflow the submitter no longer has an id for
///     (§18). Identity, not authority: it says "this is mine to display", never "this is safe to act on".
/// </param>
/// <param name="NodeNames">
///     The ordered logical node names — the tab maps these to friendly stage labels and counts them
///     for "step X of Y".
/// </param>
/// <param name="CurrentNodeIndex">Zero-based index of the node currently running (or reached).</param>
/// <param name="CurrentNodeFraction">The current node's advisory completion in 0..1, for the overall bar.</param>
/// <param name="CompletedItems">Items finished within the current node (files copied/tagged), for the "file 7 of 40" line.</param>
/// <param name="TotalItems">Total items in the current node's collection (0 when the node is not item-based).</param>
/// <param name="Message">Optional short status text from the node ("Copying track 7 of 40").</param>
/// <param name="Status">The workflow's UI-facing lifecycle state.</param>
public sealed record WorkflowStatusSnapshot(
    WorkflowId Id,
    string Kind,
    string? Origin,
    ImmutableArray<string> NodeNames,
    int CurrentNodeIndex,
    double CurrentNodeFraction,
    int CompletedItems,
    int TotalItems,
    string? Message,
    WorkflowStatus Status);