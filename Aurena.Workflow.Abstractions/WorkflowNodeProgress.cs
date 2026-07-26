// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Workflow.Abstractions;

/// <summary>
///     A node's <b>advisory</b> progress — the "file 7 of 40" the UI shows. It is deliberately ephemeral:
///     the engine never persists it, and on resume the node re-derives it from the world (§5.1, §7). Never
///     trust it for correctness; it is for display only.
/// </summary>
/// <param name="Fraction">Completion in the range 0..1, for an overall bar.</param>
/// <param name="CompletedItems">Items finished so far (files copied/encoded).</param>
/// <param name="TotalItems">Total items in this node's collection (0 when the node is not item-based).</param>
/// <param name="Message">Optional short human-readable status ("Copying track 7 of 40").</param>
public readonly record struct WorkflowNodeProgress(
    double Fraction,
    int CompletedItems,
    int TotalItems,
    string? Message = null)
{
    /// <summary>No progress reported yet (a node that has not started, or has no item granularity).</summary>
    public static WorkflowNodeProgress None => new(0d, 0, 0, null);

    /// <summary>Progress across a known number of items, with the fraction derived from the counts.</summary>
    public static WorkflowNodeProgress ForItems(int completed, int total, string? message = null) =>
        new(total <= 0 ? 0d : Math.Clamp((double)completed / total, 0d, 1d), completed, total, message);
}
