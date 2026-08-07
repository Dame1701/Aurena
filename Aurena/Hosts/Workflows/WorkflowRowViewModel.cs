// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.Reactive;
using Aurena.Core.Events;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using ReactiveUI;

namespace Aurena.Hosts.Workflows;

/// <summary>
///     What a row can ask the hub to do on its behalf. The row raises the intent and the hub owns both the
///     engine call and the list it lives in — a row must not be able to remove itself from a collection it does
///     not own, and this keeps it free of <c>IWorkflowEngine</c>.
/// </summary>
internal sealed record WorkflowRowActions(
    Func<WorkflowRowViewModel, Task> Cancel,
    Func<WorkflowRowViewModel, Task> Retry,
    Func<WorkflowRowViewModel, Task> Delete);

/// <summary>
///     One row in the Workflows tab (§12.5): a single workflow, projected from the immutable
///     <see cref="WorkflowStatusSnapshot" /> stream and drawn as a left-to-right node diagram. It holds no
///     engine state of its own — the three actions it offers are handed in by the hub. Its setters are only
///     ever written on the UI thread (the hub marshals every bus event), so plain <see cref="ReactiveObject" />
///     is enough.
/// </summary>
internal sealed class WorkflowRowViewModel : ReactiveObject
{
    // Rows resolve each node's declared presentation (icon, title) through the registry.
    private readonly IWorkflowNodeRegistry _registry;

    // Set when the hub asks the row to leave the Active list; run once the view's exit animation reports done.
    private Action? _onExitCompleted;

    public WorkflowRowViewModel(WorkflowId id, IWorkflowNodeRegistry registry, WorkflowRowActions actions)
    {
        Id = id;
        _registry = registry;
        ExitCompletedCommand = ReactiveCommand.Create(RaiseExitCompleted);

        // Each action is gated on the state that makes it meaningful, so the buttons cannot be clicked into a
        // refusal. The engine re-checks anyway — a row is only as fresh as the last snapshot it was painted from.
        CancelCommand = ReactiveCommand.CreateFromTask(
            () => actions.Cancel(this), this.WhenAnyValue(x => x.CanCancel));
        RetryCommand = ReactiveCommand.CreateFromTask(
            () => actions.Retry(this), this.WhenAnyValue(x => x.CanRetry));
        DeleteCommand = ReactiveCommand.CreateFromTask(
            () => actions.Delete(this), this.WhenAnyValue(x => x.CanDelete));
    }

    public WorkflowId Id { get; }

    /// <summary>The workflow's friendly kind label ("Write tags — Abbey Road").</summary>
    public string Kind
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    /// <summary>Coarse overall completion, 0..100, shown as a percentage beside the status badge.</summary>
    public double Percent
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>The workflow's lifecycle state, shown as a small badge.</summary>
    public WorkflowStatus Status
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>The clock time this workflow finished, for the recently-completed list; empty while active.</summary>
    public string Finished
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    /// <summary>Drives the "needs attention" styling on a faulted row.</summary>
    public bool IsFaulted => Status == WorkflowStatus.Faulted;

    /// <summary>Cancellable while there is still a run to stop — queued (dropped) or running (token tripped).</summary>
    public bool CanCancel => Status is WorkflowStatus.Queued or WorkflowStatus.Running;

    /// <summary>
    ///     A workflow that failed or was cancelled can be retried; the engine resumes it at the node it
    ///     stopped on. Cancel a scan or an export, clear whatever prompted the stop, and Retry picks it up there.
    /// </summary>
    public bool CanRetry => Status is WorkflowStatus.Faulted or WorkflowStatus.Cancelled;

    /// <summary>
    ///     Deletable once it is no longer live. Cancel first if you want rid of something still running — the
    ///     engine refuses to delete a record its executor is still writing to.
    /// </summary>
    public bool CanDelete => Status is WorkflowStatus.Completed or WorkflowStatus.Cancelled or WorkflowStatus.Faulted;

    public ReactiveCommand<Unit, Unit> CancelCommand { get; }

    public ReactiveCommand<Unit, Unit> RetryCommand { get; }

    public ReactiveCommand<Unit, Unit> DeleteCommand { get; }

    /// <summary>
    ///     Whether the row is playing its exit animation before moving to the finished list — bound by the
    ///     view's SlideOut behaviour, which runs <see cref="ExitCompletedCommand" /> when the animation ends.
    /// </summary>
    public bool IsLeaving
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>
    ///     Run by the view the instant the exit animation finishes, so the hub moves the row to the finished
    ///     list exactly then — driven by the animation's completion, never a guessed delay.
    /// </summary>
    public ReactiveCommand<Unit, Unit> ExitCompletedCommand { get; }

    /// <summary>The workflow's nodes in execution order — the diagram's cards.</summary>
    public ObservableCollection<WorkflowNodeRowViewModel> Nodes { get; } = [];

    /// <summary>Stamp the finish time when the workflow moves to the recently-completed list.</summary>
    public void MarkFinished(DateTimeOffset when) => Finished = when.ToString("HH:mm:ss");

    /// <summary>
    ///     Drop the finish time when a retried workflow comes back out of the finished list — it has not
    ///     finished any more, and the stale timestamp would sit beside a running row.
    /// </summary>
    public void ClearFinished() => Finished = string.Empty;

    /// <summary>
    ///     Begin the exit: raises <see cref="IsLeaving" /> so the view animates the row out, and remembers
    ///     what to run once that animation completes.
    /// </summary>
    public void BeginExit(Action onCompleted)
    {
        _onExitCompleted = onCompleted;
        IsLeaving = true;
    }

    /// <summary>
    ///     Clear the leaving flag before the row is re-shown in the finished list (a fresh container, so it
    ///     plays its entrance rather than another exit).
    /// </summary>
    public void ResetForArchive() => IsLeaving = false;

    private void RaiseExitCompleted()
    {
        var callback = _onExitCompleted;
        _onExitCompleted = null;
        callback?.Invoke();
    }

    public void Update(WorkflowStatusSnapshot snapshot)
    {
        var nodeCount = snapshot.NodeNames.Length;

        Kind = snapshot.Kind;
        Percent = nodeCount == 0
            ? 0
            : Math.Clamp((snapshot.CurrentNodeIndex + snapshot.CurrentNodeFraction) / nodeCount * 100d, 0d, 100d);
        Status = snapshot.Status;
        this.RaisePropertyChanged(nameof(IsFaulted));

        // Which actions apply is entirely a function of Status, so they re-evaluate whenever it moves — that is
        // what makes a running row's Cancel become a finished row's Delete without the hub rebuilding anything.
        this.RaisePropertyChanged(nameof(CanCancel));
        this.RaisePropertyChanged(nameof(CanRetry));
        this.RaisePropertyChanged(nameof(CanDelete));

        RefreshNodes(snapshot);
    }

    // Prefer the node's own message (e.g. "track.flac · 45 MB / 120 MB" from a streaming copy); fall back to the
    // item count.
    private static string DetailFor(WorkflowStatusSnapshot snapshot) =>
        !string.IsNullOrEmpty(snapshot.Message)
            ? snapshot.Message
            : snapshot.TotalItems > 0
                ? $"File {snapshot.CompletedItems} of {snapshot.TotalItems}"
                : string.Empty;

    // A node's status is a projection of the workflow's current index: everything before it has succeeded, and
    // the current node carries the workflow's live state (Running, or the terminal state if it ended there).
    // What follows depends on how the workflow ended — after a failure the remaining nodes never ran and never
    // will (Skipped), whereas in a healthy workflow they are simply still to come (Pending). Completed
    // workflows have index == count, so every node reads as Done.
    private static WorkflowNodeDisplayStatus NodeStatusFor(int position, WorkflowStatusSnapshot snapshot)
    {
        if (position < snapshot.CurrentNodeIndex)
        {
            return WorkflowNodeDisplayStatus.Done;
        }

        if (position > snapshot.CurrentNodeIndex)
        {
            return snapshot.Status is WorkflowStatus.Faulted or WorkflowStatus.Cancelled
                ? WorkflowNodeDisplayStatus.Skipped
                : WorkflowNodeDisplayStatus.Pending;
        }

        return snapshot.Status switch
        {
            WorkflowStatus.Running => WorkflowNodeDisplayStatus.Running,
            WorkflowStatus.Faulted => WorkflowNodeDisplayStatus.Faulted,
            WorkflowStatus.Cancelled => WorkflowNodeDisplayStatus.Cancelled,
            // Queued: the current node is picked out to run and spinning up — Initialising, not the idle
            // Waiting the not-yet-reached nodes show.
            WorkflowStatus.Queued => WorkflowNodeDisplayStatus.Initialising,
            _ => WorkflowNodeDisplayStatus.Pending
        };
    }

    // Build the card list once (the names never change for a workflow), then refresh each node's status in place
    // from the snapshot so the diagram updates live without rebuilding the collection.
    private void RefreshNodes(WorkflowStatusSnapshot snapshot)
    {
        if (Nodes.Count != snapshot.NodeNames.Length)
        {
            Nodes.Clear();
            var last = snapshot.NodeNames.Length - 1;
            for (var i = 0; i < snapshot.NodeNames.Length; i++)
            {
                var name = snapshot.NodeNames[i];
                var display = _registry.TryGetDisplay(name, out var declared)
                    ? declared
                    : WorkflowNodeDisplay.Unknown(name);

                // Ports fall out of the node's place in the linear chain — an input pill when something precedes
                // it, an output pill (and the connector to the next card) when something follows.
                Nodes.Add(new WorkflowNodeRowViewModel(display, i > 0, i < last));
            }
        }

        for (var i = 0; i < Nodes.Count; i++)
        {
            var status = NodeStatusFor(i, snapshot);
            var detail = status == WorkflowNodeDisplayStatus.Running ? DetailFor(snapshot) : string.Empty;
            var percent = status switch
            {
                // The running node carries the live fraction (byte-aware for a streaming copy).
                WorkflowNodeDisplayStatus.Running => Math.Clamp(snapshot.CurrentNodeFraction * 100d, 0d, 100d),
                WorkflowNodeDisplayStatus.Done => 100d,
                // A failed node fills completely in red rather than freezing part-filled — the fill reads as
                // "this is the node that ended it", not as progress.
                WorkflowNodeDisplayStatus.Faulted or WorkflowNodeDisplayStatus.Cancelled => 100d,
                _ => 0d
            };
            Nodes[i].Set(status, detail, percent);
        }
    }
}