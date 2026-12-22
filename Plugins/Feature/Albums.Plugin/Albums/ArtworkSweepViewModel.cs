// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using Albums.Plugin.Artwork;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Aurena.Extensibility;
using Aurena.UI;
using Aurena.Workflow.Abstractions;
using Avalonia.Threading;
using ReactiveUI;

namespace Albums.Plugin.Albums;

// The Albums tab's window onto the artwork sweep: a read-only projection of the workflow engine's status
// stream (progress, message, cancel) plus the manual "Fetch artwork" submission. The sweep itself is a node
// the engine owns, so this holds no execution state -- the grid view model only embeds it.
internal sealed class ArtworkSweepViewModel : ViewModelBase
{
    private readonly IWorkflowEngine _workflowEngine;
    private WorkflowId? _workflowId;

    public ArtworkSweepViewModel(IMemoryMessageBus messageBus, IWorkflowEngine workflowEngine, IDispatcher dispatcher)
        : base(dispatcher, messageBus)
    {
        _workflowEngine = workflowEngine;

        // The Album tab only *observes* the artwork workflow: this projection of the engine's status stream
        // drives the progress + cancel affordance and holds no execution state of its own.
        SubscribeOnUi<WorkflowStatusChangedEvent>(e => OnWorkflowStatus(e.Status));

        ScanCommand = ReactiveCommand.CreateFromTask(SubmitAsync, this.WhenAnyValue(x => x.IsActive, active => !active));
        CancelCommand = ReactiveCommand.CreateFromTask(CancelAsync, this.WhenAnyValue(x => x.IsCancellable));
    }

    // The artwork sweep runs as a workflow the engine owns; the next four are a read-only projection of its
    // status stream, written only on the UI lane (in OnWorkflowStatus). The tab shows progress and offers a
    // cancel without holding any execution state of its own.
    public bool IsActive
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public double Progress
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string StatusMessage
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    // Progress lights whenever the artwork node is running, in any workflow (a standalone sweep or a library
    // scan that has reached its artwork stage — §12.4). Cancel, though, is offered only for the tab's own
    // standalone sweep: cancelling a node cancels its whole workflow, so a Cancel on a library scan's artwork
    // stage would silently abort the entire scan. Shape (an artwork-only workflow), not origin, decides — a
    // sweep recovered after a restart has no in-memory owner but is still safe to cancel (§12.4/§18.3).
    public bool IsCancellable
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReactiveCommand<Unit, Unit> ScanCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelCommand { get; }

    // The manual "Fetch artwork" sweep: the same artwork node the post-scan contributor builds, over the whole
    // library (empty pool set) — there's no telling which pools hold albums, so a full sweep is the point.
    // Submitted exactly as a Scan-tab artwork run would be: exclusive on the shared media-library scan lane (so it
    // can't run alongside a scan or a second sweep and double-fetch), and stamped with the scan origin so the Scan
    // tab tracks it (its status message + per-pool breathing) just like its own scans. This tab still shows the
    // sweep too — its projection recognises the running artwork node by shape, not origin.
    private async Task SubmitAsync() =>
        await _workflowEngine.SubmitAsync(new WorkflowDefinition(
            "Scan library",
            [ArtworkScanNode.Definition()],
            new WorkflowResourceKey(WorkflowResourceKeys.MediaLibraryScan),
            WorkflowOrigins.MediaLibraryScan));

    private async Task CancelAsync()
    {
        if (_workflowId is { } id)
        {
            await _workflowEngine.CancelAsync(id);
        }
    }

    // Read-only projection of the engine's status stream onto the tab's artwork affordance. Runs on the UI
    // lane (SubscribeOnUi), so every write to the projection state is single-threaded. The stream carries
    // every workflow in the app, so this answers two separate questions about each one — see below.
    private void OnWorkflowStatus(WorkflowStatusSnapshot status)
    {
        // Terminal first, and judged only on the id: a finished workflow reports an index past its last node,
        // so the "is the artwork node running" test below cannot recognise it. Clearing only the sweep we are
        // tracking is what lets a later queued sweep that has already announced itself keep the affordance lit
        // through the hand-off.
        if (status.Status is WorkflowStatus.Completed or WorkflowStatus.Cancelled or WorkflowStatus.Faulted)
        {
            if (status.Id == _workflowId)
            {
                Clear();
            }

            return;
        }

        // Light whenever the artwork node is the one *running* — the standalone sweep or a library scan that has
        // reached its artwork stage (§12.4). Not gated on origin: a scan's artwork progress is still artwork
        // progress this tab should show. Asking whether the workflow merely *contains* the node would instead
        // light the affordance from the first scan pool onwards.
        if (CurrentNodeOf(status) != ArtworkScanNode.LogicalName)
        {
            // The sweep we are tracking has moved on to a later node — a library scan going from its artwork
            // stage to loudness analysis. The sweep is over even though its workflow is not, so the terminal
            // branch above will not fire for the rest of that (long) run: clear here, or the footer keeps
            // showing the last album illustrated until the whole scan ends. Guarded on the tracked id for the
            // same reason the terminal branch is — the stream carries every workflow in the app.
            if (status.Id == _workflowId)
            {
                Clear();
            }

            return;
        }

        _workflowId = status.Id;
        IsActive = true;

        // Cancel only the tab's own standalone sweep — an artwork-only workflow. Cancelling a node cancels its
        // whole workflow, so a Cancel on a library scan's artwork stage would abort the entire scan; the
        // Workflows tab already offers that on its row.
        IsCancellable = status.NodeNames.Length == 1;

        Progress = status.CurrentNodeFraction;
        StatusMessage = status.Message ?? "Fetching artwork…";
    }

    private void Clear()
    {
        _workflowId = null;
        IsActive = false;
        IsCancellable = false;
        Progress = 0;
        StatusMessage = string.Empty;
    }

    private static string? CurrentNodeOf(WorkflowStatusSnapshot status) =>
        status.CurrentNodeIndex >= 0 && status.CurrentNodeIndex < status.NodeNames.Length
            ? status.NodeNames[status.CurrentNodeIndex]
            : null;

    // Adopt a sweep that is already in flight. Launch recovery re-emits a recovered workflow's status while
    // the host is still starting hosted services — before this tab exists to hear it — so relying on the live
    // stream alone would leave a recovered sweep running invisibly here until its next progress tick (§18.4).
    // Narrow race accepted: a sweep that finishes between the query and this apply leaves the affordance lit
    // until the next sweep's terminal status clears it.
    public async Task AdoptInFlightAsync()
    {
        var active = await _workflowEngine.GetActiveAsync();
        await RunOnUi(() =>
        {
            foreach (var status in active)
            {
                OnWorkflowStatus(status);
            }
        });
    }
}
