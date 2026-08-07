// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.UI.Icons;
using Aurena.Workflow.Abstractions;
using ReactiveUI;

namespace Aurena.Hosts.Workflows;

/// <summary>
///     One node's status as shown in the workflow's node diagram — a projection of the workflow's current
///     node index, not a separately-tracked state.
/// </summary>
internal enum WorkflowNodeDisplayStatus
{
    /// <summary>Has not run yet, and still might.</summary>
    Pending,

    /// <summary>
    ///     The current node of a queued workflow — picked out to run and spinning up, but not yet reporting
    ///     progress. Distinct from <see cref="Pending" /> so it reads as "Initialising" (starting) rather than
    ///     the idle "Waiting" its still-to-come successors show.
    /// </summary>
    Initialising,

    Running,

    Done,

    Faulted,

    Cancelled,

    /// <summary>
    ///     Never ran, and never will: it sits downstream of the node that failed or was cancelled. Distinct
    ///     from <see cref="Pending" /> so the diagram can fade it out — "did not run" and "has not run yet"
    ///     look identical otherwise.
    /// </summary>
    Skipped
}

/// <summary>
///     One node in a workflow's diagram: how it presents itself (declared by the node's own registration) plus
///     its derived live status. Built once from the workflow's ordered node names and refreshed in place from
///     each status snapshot (nodes before the current index are Done, the current one carries the workflow's
///     state, the rest are Pending — or Skipped when the workflow failed) — so no per-node engine data is
///     needed. UI-thread only, like its parent row.
/// </summary>
internal sealed class WorkflowNodeRowViewModel : ReactiveObject
{
    public WorkflowNodeRowViewModel(WorkflowNodeDisplay display, bool hasInput, bool hasOutput)
    {
        Icon = WorkflowNodeIcons.For(display.IconName);
        Title = display.Label;
        Description = display.Description;
        HasInput = hasInput;
        HasOutput = hasOutput;
    }

    /// <summary>The glyph declared by the node's registration, resolved for rendering.</summary>
    public IconDescriptor Icon { get; }

    /// <summary>The node's short title ("Write tags").</summary>
    public string Title { get; }

    /// <summary>The node's one-line explanation, shown on hover.</summary>
    public string Description { get; }

    /// <summary>Whether the node has a predecessor — draws the inbound port pill. False on the first node.</summary>
    public bool HasInput { get; }

    /// <summary>
    ///     Whether the node has a successor — draws the outbound port pill and the connector arrow to the
    ///     next card. False on the last node.
    /// </summary>
    public bool HasOutput { get; }

    public WorkflowNodeDisplayStatus Status
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = WorkflowNodeDisplayStatus.Pending;

    /// <summary>The line shown inside the card: the running node's advisory detail, or its state.</summary>
    public string StatusText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "Waiting";

    /// <summary>The node's live completion, 0..100, driving the card's fill.</summary>
    public double Percent
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public void Set(WorkflowNodeDisplayStatus status, string detail, double percent)
    {
        Status = status;
        Percent = percent;

        // The running node prefers its own advisory line ("File 7 of 40"); everything else names its state.
        StatusText = status switch
        {
            WorkflowNodeDisplayStatus.Running => string.IsNullOrEmpty(detail) ? "Running" : detail,
            WorkflowNodeDisplayStatus.Initialising => "Initialising",
            WorkflowNodeDisplayStatus.Done => "Done",
            WorkflowNodeDisplayStatus.Faulted => "Failed",
            WorkflowNodeDisplayStatus.Cancelled => "Cancelled",
            WorkflowNodeDisplayStatus.Skipped => "Did not run",
            _ => "Waiting"
        };
    }
}