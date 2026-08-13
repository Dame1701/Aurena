// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.Reactive;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.UI.Icons;
using Aurena.Workflow.Abstractions;
using Avalonia.Threading;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.Logging;
using ReactiveUI;

namespace Aurena.Hosts.Workflows;

/// <summary>
///     The Workflows tab (§12.5): a host-owned <see cref="MediaPluginViewModel" /> (so it appears as a top-level
///     tab, like Scan) that observes the engine's <see cref="WorkflowStatusChangedEvent" /> stream and draws each
///     workflow as a node diagram, live and recently finished. Each row offers the actions its state allows —
///     cancel while there is a run to stop, retry once it has faulted, delete once it is no longer live — which
///     the hub performs, because it owns both the engine and the lists a row moves between. The debug "enqueue a
///     fake workflow" actions drive rows end-to-end without real work to watch.
/// </summary>
internal sealed class WorkflowsHubViewModel : MediaPluginViewModel
{
    private readonly IWorkflowEngine _engine;
    private readonly ILogger<WorkflowsHubViewModel> _logger;

    // Held to publish the node-sizing preference on toggle; the base keeps its own copy private.
    private readonly IMemoryMessageBus _messageBus;

    // Rows resolve each node's declared presentation (icon, title, ports) through the registry, so the host
    // never hardcodes a label for a node another plugin owns.
    private readonly IWorkflowNodeRegistry _registry;

    // Handed to every row so it can offer cancel/retry/delete without holding the engine itself.
    private readonly WorkflowRowActions _rowActions;

    // Retention limit, editable in Settings. Held rather than read once so a change applies without a restart.
    private readonly WorkflowsSettings _settings;

    // Whether the view is currently realised — gates whether a finished row waits for its exit animation.
    private bool _viewAttached;

    // Whether the one-time startup catch-up has run. The tab's status subscription is set up in the constructor
    // and lives for the whole session (this VM is a singleton, so it is never torn down on a tab switch), which
    // means the rows stay current on their own once seeded — re-adopting on every re-activation would only be
    // destructive. Guards InitialiseAsync so it reconciles once, not every time the tab is shown.
    private bool _caughtUp;

    public WorkflowsHubViewModel(
        IMemoryMessageBus messageBus,
        IWorkflowEngine engine,
        IWorkflowNodeRegistry registry,
        WorkflowsSettings settings,
        IDispatcher dispatcher,
        ILogger<WorkflowsHubViewModel> logger)
        : base(dispatcher, messageBus)
    {
        _engine = engine;
        _logger = logger;
        _messageBus = messageBus;
        _registry = registry;
        _settings = settings;
        _rowActions = new WorkflowRowActions(CancelRowAsync, RetryRowAsync, DeleteRowAsync);

        ClearRecentCommand = ReactiveCommand.CreateFromTask(ClearRecentAsync);
        ToggleNodeSizingCommand = ReactiveCommand.Create(ToggleNodeSizing);
        NodesFillRow = _settings.NodesFillRow;

        SubscribeOnUi<WorkflowStatusChangedEvent>(e => OnStatusChanged(e.Status));

        // The limit is both what is shown and what is kept, so a change has to reach the database as well as
        // the list — trim to the new value, then reload so the two agree.
        SubscribeOnUi<WorkflowsSettingsChangedEvent>(e =>
        {
            _settings.MaxRecent = e.MaxRecent;
            FireAndForget.Run(ApplyRetentionAsync, _logger);
        });
    }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.FlowArrow;
    public override string FriendlyName => "Workflows";
    public override string PluginName => "Workflows";

    /// <summary>The in-flight / queued workflows, newest activity reflected in place. UI-thread only.</summary>
    public ObservableCollection<WorkflowRowViewModel> Workflows { get; } = [];

    /// <summary>Recently finished workflows (completed / cancelled / faulted), newest first, capped. UI-thread only.</summary>
    public ObservableCollection<WorkflowRowViewModel> RecentWorkflows { get; } = [];

    public int QueuedCount
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int RunningCount
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int FaultedCount
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>Whether there are active (queued/running) workflows — shows the Active section.</summary>
    public bool HasWorkflows
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>Whether there are recently-finished workflows — shows the Recently completed section.</summary>
    public bool HasRecentWorkflows
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>Drives the empty "engine running" state: nothing active and nothing recent.</summary>
    public bool IsIdle => !HasWorkflows && !HasRecentWorkflows;

    /// <summary>
    ///     How the diagram sizes its node cards: <c>true</c> stretches them to fill the row, <c>false</c> gives
    ///     each a fixed width (a long chain then scrolls). Bound by the chain panel and toggled from the footer;
    ///     seeded from the persisted setting and written back on every flip.
    /// </summary>
    public bool NodesFillRow
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(NodeSizingIcon));
            this.RaisePropertyChanged(nameof(NodeSizingTooltip));
        }
    }

    /// <summary>The footer toggle's glyph, reflecting the current mode: fill shows "contract", fixed shows "expand".</summary>
    public IconDescriptor NodeSizingIcon => NodesFillRow
        ? PackIconPhosphorIconsKind.ArrowsInLineHorizontal
        : PackIconPhosphorIconsKind.ArrowsOutLineHorizontal;

    /// <summary>The footer toggle's tooltip, naming the mode it switches to.</summary>
    public string NodeSizingTooltip => NodesFillRow
        ? "Fixed node width"
        : "Stretch nodes to fill the row";

    public ReactiveCommand<Unit, Unit> ClearRecentCommand { get; }

    public ReactiveCommand<Unit, Unit> ToggleNodeSizingCommand { get; }

    protected override void ScanForMedia()
    {
    }

    // Flip the node-sizing mode and persist it. The setting singleton is the authority the next launch reads
    // from, so it is updated here alongside the bound property; the event carries the change to the database.
    private void ToggleNodeSizing()
    {
        NodesFillRow = !NodesFillRow;
        _settings.NodesFillRow = NodesFillRow;
        _messageBus.Publish(new WorkflowsDisplaySettingsChangedEvent(NodesFillRow));
    }

    /// <summary>
    ///     Load the tab's state back from the engine <b>once</b>, the first time it is realised, so it shows what
    ///     is actually there rather than only what it happened to watch since launch. Active workflows are adopted
    ///     <b>first</b> — a recovered scan is then the first thing on screen — before the finished list is rebuilt.
    ///     Retention is applied as part of that rebuild: the limit may have been lowered while the app was closed,
    ///     and the list must never show rows that are about to be trimmed away.
    ///
    ///     This runs only on the first activation, not on every tab switch. The status subscription that keeps the
    ///     rows current is set up in the constructor and never torn down (this VM is a singleton), so once the
    ///     catch-up has seeded the lists the live stream owns them. Re-running it on re-activation would re-read
    ///     the coarse <see cref="IWorkflowEngine.GetActiveAsync" /> snapshot — which carries no live progress
    ///     (§7) — over the top of a row the live stream has already advanced, resetting its node's fill and detail
    ///     to nothing until the next tick: the "it pauses when I switch back" the tab used to show.
    /// </summary>
    protected override async Task InitialiseAsync()
    {
        if (_caughtUp)
        {
            return;
        }

        _caughtUp = true;
        await AdoptActiveWorkflowsAsync();
        await ApplyRetentionAsync();
    }

    // Surface the workflows the engine already has in flight. Launch recovery re-queues an interrupted workflow
    // and re-emits its status once during host startup — before this tab is realised to hear it (§18.4) — so
    // relying on the live stream alone would leave a recovered workflow (e.g. a long loudness resume that reports
    // no progress for minutes) running invisibly here until its next status change. Adopting the engine's active
    // set on activation shows it straight away, mirroring the Scan tab's AdoptInFlightScanAsync guard. Feeding
    // each snapshot through the same OnStatusChanged the live stream uses keeps one path owning where a row lives.
    private async Task AdoptActiveWorkflowsAsync()
    {
        var active = await _engine.GetActiveAsync();
        await RunOnUi(() =>
        {
            foreach (var snapshot in active)
            {
                OnStatusChanged(snapshot);
            }
        });
    }

    // Trim the database to the retention limit, then rebuild the finished list from what survives. Doing it in
    // that order is what keeps the tab and the database in agreement — the list is a view of the records, never
    // its own separate memory.
    private async Task ApplyRetentionAsync()
    {
        var keep = Math.Clamp(_settings.MaxRecent, WorkflowsSettings.MinimumRecent, WorkflowsSettings.MaximumRecent);
        await _engine.TrimFinishedAsync(keep);
        var finished = await _engine.GetFinishedAsync(keep);

        await RunOnUi(() =>
        {
            RecentWorkflows.Clear();
            foreach (var entry in finished)
            {
                var row = new WorkflowRowViewModel(entry.Status.Id, _registry, _rowActions);
                row.Update(entry.Status);
                row.MarkFinished(entry.FinishedAt.ToLocalTime());
                RecentWorkflows.Add(row);
            }

            RecomputeCounts();
        });
    }

    /// <summary>
    ///     The view calls these as it attaches/detaches. The exit animation only exists while the view is
    ///     realised (the host swaps plugin views on tab change), so a finished row is archived on the animation's
    ///     completion when the view is present, and immediately — no stranded rows — when it is not.
    /// </summary>
    public void NotifyViewAttached() => _viewAttached = true;

    public void NotifyViewDetached()
    {
        _viewAttached = false;

        // No view left to report the exit animations done — finalise any rows mid-exit now.
        foreach (var row in Workflows.Where(w => w.IsLeaving).ToList())
        {
            ArchiveActiveRow(row);
        }
    }

    // Upsert the row for a status change. Queued/Running update the Active list in place; a terminal state
    // (Completed / Cancelled / Faulted) plays the row out of Active and into the Recently completed list (newest
    // first, capped), so a fast real workflow leaves a visible trace instead of vanishing.
    private void OnStatusChanged(WorkflowStatusSnapshot snapshot)
    {
        var active = Workflows.FirstOrDefault(w => w.Id == snapshot.Id);

        // A retried workflow reports Queued again while its row is sitting in the finished list. Pull it back
        // out, or the tab would show the same workflow twice — once running, once as the failure it just left.
        if (active is null &&
            snapshot.Status is not (WorkflowStatus.Completed or WorkflowStatus.Cancelled or WorkflowStatus.Faulted))
        {
            var archived = RecentWorkflows.FirstOrDefault(w => w.Id == snapshot.Id);
            if (archived is not null)
            {
                RecentWorkflows.Remove(archived);
                archived.ClearFinished();
                archived.Update(snapshot);
                Workflows.Add(archived);
                RecomputeCounts();
                return;
            }
        }

        if (snapshot.Status is WorkflowStatus.Completed or WorkflowStatus.Cancelled or WorkflowStatus.Faulted)
        {
            if (active is not null)
            {
                active.Update(snapshot);

                // Slide the row out, then move it to the finished list the instant that animation completes;
                // without a view to animate it, move it straight away.
                if (_viewAttached)
                {
                    active.BeginExit(() => ArchiveActiveRow(active));
                }
                else
                {
                    ArchiveActiveRow(active);
                }
            }
            else
            {
                // Completed before we ever saw it active — straight into the finished list.
                var row = new WorkflowRowViewModel(snapshot.Id, _registry, _rowActions);
                row.Update(snapshot);
                Archive(row);
            }
        }
        else if (active is null)
        {
            var row = new WorkflowRowViewModel(snapshot.Id, _registry, _rowActions);
            row.Update(snapshot);
            Workflows.Add(row);
        }
        else
        {
            active.Update(snapshot);
        }

        RecomputeCounts();
    }

    // Move a leaving Active row into the finished list. Guards against a double call (the animation completing
    // and a view detach racing) via the Remove result.
    private void ArchiveActiveRow(WorkflowRowViewModel row)
    {
        if (!Workflows.Remove(row))
        {
            return;
        }

        row.ResetForArchive();
        Archive(row);
        RecomputeCounts();
    }

    private void Archive(WorkflowRowViewModel row)
    {
        row.MarkFinished(DateTimeOffset.Now);
        RecentWorkflows.Insert(0, row);

        // Falling off the end of the list means falling out of the database — the limit is retention, not just
        // display, so anything the user can no longer see is genuinely gone rather than accumulating unseen.
        var keep = Math.Clamp(_settings.MaxRecent, WorkflowsSettings.MinimumRecent, WorkflowsSettings.MaximumRecent);
        while (RecentWorkflows.Count > keep)
        {
            var evicted = RecentWorkflows[^1];
            RecentWorkflows.RemoveAt(RecentWorkflows.Count - 1);
            FireAndForget.Run(() => _engine.DeleteAsync(evicted.Id), _logger);
        }
    }

    private void RecomputeCounts()
    {
        QueuedCount = Workflows.Count(w => w.Status == WorkflowStatus.Queued);
        RunningCount = Workflows.Count(w => w.Status == WorkflowStatus.Running);
        FaultedCount = RecentWorkflows.Count(w => w.Status == WorkflowStatus.Faulted);
        HasWorkflows = Workflows.Count > 0;
        HasRecentWorkflows = RecentWorkflows.Count > 0;
        this.RaisePropertyChanged(nameof(IsIdle));
    }

    // ─── Row actions ──────────────────────────────────────────────────────────
    // The row raises the intent; the hub calls the engine and owns the lists. Cancel and retry need no list
    // work at all — the resulting status snapshot moves the row on its own, which keeps one path responsible
    // for where a row lives. Delete is the exception: nothing is reported for a workflow that no longer exists.

    // "Clear" now deletes rather than hides: with the list backed by the database, hiding rows would recreate
    // exactly the invisible pile that reading them back was meant to end.
    private async Task ClearRecentAsync()
    {
        foreach (var row in RecentWorkflows.ToList())
        {
            await _engine.DeleteAsync(row.Id);
        }

        RecentWorkflows.Clear();
        RecomputeCounts();
    }

    private Task CancelRowAsync(WorkflowRowViewModel row) => _engine.CancelAsync(row.Id);

    private Task RetryRowAsync(WorkflowRowViewModel row) => _engine.RetryAsync(row.Id);

    private async Task DeleteRowAsync(WorkflowRowViewModel row)
    {
        // Only drop the row if the engine actually forgot the workflow. It refuses while one is live, and a
        // row the user clicked may have been painted before the workflow moved on.
        if (!await _engine.DeleteAsync(row.Id))
        {
            return;
        }

        RecentWorkflows.Remove(row);
        Workflows.Remove(row);
        RecomputeCounts();
    }
}