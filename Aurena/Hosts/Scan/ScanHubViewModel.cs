// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Reactive;
using System.Collections.Immutable;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Aurena.Extensibility;
using Aurena.UI;
using Aurena.UI.Icons;
using Aurena.Workflow.Abstractions;
using Avalonia.Threading;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.Configuration;
using ReactiveUI;

namespace Aurena.Hosts.Scan;

// The unified Scan tab. Submits one library-scan workflow (a scan-pool node over the selected pools,
// followed by whatever plugins contribute post-scan — the album artwork sweep today) and observes it
// through the engine's status stream, rather than driving the walk itself. The scan-pool node runs the
// shared directory walk across every registered IMediaScanConsumer; this tab renders what each media pool
// turned up. The plugins still own their persistence; this is purely orchestration + presentation.
internal sealed class ScanHubViewModel : MediaPluginViewModel
{
    // The workflow is exclusive on this key so two scans never overlap (§12.4); a second Start while one runs
    // is prevented at the button by IsScanning, and would queue behind it if it ever slipped through.
    private static readonly WorkflowResourceKey ScanExclusiveKey = new("scan");

    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;

    // Post-scan follow-on nodes, built by whoever contributes them (the album plugin appends its artwork
    // sweep). The host never names those nodes — a plugin's absence just removes its follow-on.
    private readonly IReadOnlyList<IPostScanContributor> _postScanContributors;

    // Each registered scan consumer: its library id (to route found items) and its display label (to
    // seed each pool's per-source tallies). Ordered to match the plugin tab order (Shell:PluginTabOrder)
    // so the tallies read in the same order as the tabs. A new scanning plugin shows up automatically.
    private readonly IReadOnlyList<(MediaLibraryId Id, string Label)> _sources;

    private readonly IWorkflowEngine _workflowEngine;

    // The scan workflow this tab is currently tracking, so Cancel acts on it and its terminal status clears
    // the scanning affordance. Null when no scan is in flight.
    private WorkflowId? _scanWorkflowId;

    public ScanHubViewModel(
        IWorkflowEngine workflowEngine,
        IEnumerable<IPostScanContributor> postScanContributors,
        IEnumerable<IMediaScanConsumer> consumers,
        IMediaPoolService mediaPoolService,
        IMemoryMessageBus messageBus,
        IConfiguration configuration,
        IDispatcher dispatcher)
        : base(dispatcher, messageBus)
    {
        _workflowEngine = workflowEngine;
        _postScanContributors = postScanContributors.ToList();
        _mediaPoolService = mediaPoolService;
        _messageBus = messageBus;
        _sources = OrderByTabOrder(consumers.ToList(), configuration["Shell:PluginTabOrder"])
            .Select(c => (c.Id, c.Label))
            .ToList();

        // Start is disabled while a scan runs, and while no pool is ticked for inclusion (a scan would
        // touch nothing); cancel is available for the duration of the scan, until a cancel is in flight.
        StartScanCommand = ReactiveCommand.CreateFromTask(StartScanAsync,
            this.WhenAnyValue(x => x.IsScanning, x => x.HasSelectedPool,
                (scanning, hasSelected) => !scanning && hasSelected));
        CancelScanCommand = ReactiveCommand.CreateFromTask(CancelScanAsync,
            this.WhenAnyValue(x => x.IsScanning, x => x.IsCancelling,
                (scanning, cancelling) => scanning && !cancelling));
        OpenMediaPoolsCommand = ReactiveCommand.Create(() =>
            _messageBus.Publish(new OpenEditorRequestedEvent("MediaPools")));

        _messageBus.Subscribe<MediaScanStartedEvent>(OnScanStarted);
        _messageBus.Subscribe<MediaScanProgressEvent>(_ => OnUi(() => Processed++));
        _messageBus.Subscribe<MediaScanPoolStartedEvent>(OnScanPoolStarted);
        _messageBus.Subscribe<MediaScanItemFoundEvent>(OnItemFound);
        _messageBus.SubscribeAsync<MediaPoolsChangedEvent>(_ => LoadPoolsAsync());

        // The scan-pool node publishes the problems its walk hit here (it can't return them the way the old
        // awaited coordinator call did), so the banner still surfaces them.
        _messageBus.Subscribe<MediaScanCompletedEvent>(OnScanCompleted);

        // The tab only *observes* its scan workflow: this projection of the engine's status stream drives the
        // scanning/cancelling affordance and holds no execution state beyond the id it is tracking.
        SubscribeOnUi<WorkflowStatusChangedEvent>(e => OnScanWorkflowStatus(e.Status));

        // The library empty-state "scan now" prompts navigate here and ask for an immediate scan.
        _messageBus.Subscribe<StartMediaScanRequestedEvent>(_ => OnUi(StartScanIfIdle));
    }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.MagnifyingGlass;
    public override string FriendlyName => "Scan";
    public override string PluginName => "Scan";

    public ObservableCollection<PoolScanTabViewModel> Pools { get; } = [];

    // Drives the empty page: without a media pool the tab points the user at the Media Pools editor
    // instead of inviting a (futile) scan.
    public bool HasMediaPool
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // Whether at least one pool's tab checkbox is ticked. Gates the Start command — scanning with every
    // pool deselected would do nothing. Kept current by subscribing to each tab's IncludeInScan.
    public bool HasSelectedPool
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public PoolScanTabViewModel? SelectedPool
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsScanning
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(IsBusy));
        }
    }

    public bool IsCancelling
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // True while the scan walk is running. Drives the cancel button's visibility.
    public bool IsBusy => IsScanning;

    public int Total
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int Processed
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string ErrorMessage
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public ReactiveCommand<Unit, Unit> StartScanCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelScanCommand { get; }

    public ReactiveCommand<Unit, Unit> OpenMediaPoolsCommand { get; }

    public override void PerformSearch(string searchTerms)
    {
    }

    protected override void ScanForMedia()
    {
        StartScanIfIdle();
    }

    // Kicks off a scan only when one isn't already running, so an external trigger (the library
    // empty-state prompt) can't fault the command by executing it while it's disabled.
    private void StartScanIfIdle()
    {
        if (!IsScanning && HasSelectedPool)
        {
            StartScanCommand.Execute().Subscribe();
        }
    }

    // Show the pool tabs as soon as the tab is opened (and keep them current as pools are added or
    // removed), so the user sees what will be scanned before pressing Start.
    protected override async Task InitialiseAsync()
    {
        await LoadPoolsAsync();
        await AdoptInFlightScanAsync();
    }

    private async Task LoadPoolsAsync()
    {
        var pools = await _mediaPoolService.GetAllAsync();
        await RunOnUi(() =>
        {
            SyncPoolTabs(pools.Select(p => (p.Id, p.Name)).ToList());
            HasMediaPool = pools.Count > 0;
        });
    }

    // Builds the pool tabs, then submits the scan workflow and returns — the walk runs inside the scan-pool
    // node on the engine's own thread, so this never blocks the UI on the scan.
    private async Task StartScanAsync()
    {
        await LoadPoolsAsync();
        if (!HasMediaPool)
        {
            return;
        }

        // Only the pools whose tab checkbox is ticked are scanned; deselecting all is a no-op so the
        // user isn't surprised by a scan that touches nothing.
        var includedPools = Pools.Where(p => p.IncludeInScan).ToList();
        if (includedPools.Count == 0)
        {
            return;
        }

        ErrorMessage = string.Empty;
        Total = 0;
        Processed = 0;
        IsCancelling = false;

        // Tabs are reconciled rather than rebuilt now, so clear the previous run's found items and
        // tallies here instead — otherwise a re-scan would append to them. Only the included pools are
        // reset, so a deselected pool keeps the results from its last scan.
        foreach (var pool in includedPools)
        {
            pool.Reset();
        }

        // Submit the scan as a workflow and observe it, rather than driving the walk here. The scan-pool node
        // runs the shared directory walk (so the scan gains recovery and Workflows-tab visibility) and any
        // contributed follow-on — the album artwork sweep — runs in the same chain (§12.4). IsScanning is set
        // now so Start disables immediately; the workflow's terminal status is what clears it again.
        var nodes = ImmutableArray.CreateBuilder<WorkflowNodeDefinition>();
        nodes.Add(new WorkflowNodeDefinition(
            ScanPoolNodeParameters.NodeName,
            new ScanPoolNodeParameters([.. includedPools.Select(p => p.PoolId)])));
        foreach (var contributor in _postScanContributors)
        {
            nodes.AddRange(contributor.BuildPostScanNodes());
        }

        _scanWorkflowId = await _workflowEngine.SubmitAsync(new WorkflowDefinition(
            "Scan library", nodes.ToImmutable(), ScanExclusiveKey, PluginName));
        IsScanning = true;
    }

    // Request cancellation of the tracked scan workflow (a no-op if none is in flight). The workflow's
    // terminal Cancelled status drives the projection below, which clears IsScanning and IsCancelling.
    private async Task CancelScanAsync()
    {
        if (_scanWorkflowId is not { } id)
        {
            return;
        }

        IsCancelling = true;
        await _workflowEngine.CancelAsync(id);
    }

    private void OnScanStarted(MediaScanStartedEvent e)
    {
        OnUi(() =>
        {
            Total = e.Total;
            Processed = 0;
        });
    }

    // The scan-pool node reports the walk's problems here once it finishes; surface them in the banner (or
    // clear it on a clean run). The walk is over, so no pool is being scanned any more — settle every
    // breathing tab title.
    private void OnScanCompleted(MediaScanCompletedEvent e)
    {
        OnUi(() =>
        {
            ErrorMessage = e.Errors.Length > 0 ? FormatErrors(e.Errors) : string.Empty;
            ClearActiveScanIndicators();
        });
    }

    // The walk has moved on to this pool: pulse its tab title and settle the others. The coordinator walks
    // pools in sequence, so exactly one tab breathes at a time.
    private void OnScanPoolStarted(MediaScanPoolStartedEvent e)
    {
        OnUi(() =>
        {
            foreach (var pool in Pools)
            {
                pool.IsActivelyScanning = pool.PoolId == e.PoolId;
            }
        });
    }

    // Stop every pool's breathing pulse. Called when the walk finishes and, as the guaranteed backstop,
    // when the scan workflow reaches a terminal state — so a cancelled scan leaves no tab still breathing.
    private void ClearActiveScanIndicators()
    {
        foreach (var pool in Pools)
        {
            pool.IsActivelyScanning = false;
        }
    }

    // Read-only projection of the engine's status stream onto the scanning affordance (on the UI lane via
    // SubscribeOnUi). Unlike the album tab's artwork projection, the whole workflow is this tab's — recognised
    // by Origin (§18) — so there is no "which node is running" test: it tracks the scan from queue to done,
    // and does not surrender the affordance when the chain reaches the contributed artwork node.
    private void OnScanWorkflowStatus(WorkflowStatusSnapshot status)
    {
        // Terminal first, judged only on the id we are tracking, so a finished scan clears the affordance
        // regardless of which node it ended on.
        if (status.Status is WorkflowStatus.Completed or WorkflowStatus.Cancelled or WorkflowStatus.Faulted)
        {
            if (status.Id == _scanWorkflowId)
            {
                _scanWorkflowId = null;
                IsScanning = false;
                IsCancelling = false;

                // Guaranteed stop for the tab-title pulse: a cancelled or faulted scan may never publish
                // MediaScanCompletedEvent, so clear here too (already on the UI lane via SubscribeOnUi).
                ClearActiveScanIndicators();
            }

            return;
        }

        if (status.Origin != PluginName)
        {
            return;
        }

        _scanWorkflowId = status.Id;
        IsScanning = true;
    }

    // Adopt a scan already in flight. Launch recovery re-emits a recovered scan's status while the host is
    // still starting hosted services — before this tab exists to hear it — so relying on the live stream alone
    // would leave a recovered scan running invisibly here until its next status change (§18.4).
    private async Task AdoptInFlightScanAsync()
    {
        var active = await _workflowEngine.GetActiveAsync();
        await RunOnUi(() =>
        {
            foreach (var status in active)
            {
                OnScanWorkflowStatus(status);
            }
        });
    }

    private void OnItemFound(MediaScanItemFoundEvent e)
    {
        OnUi(() =>
        {
            var tab = Pools.FirstOrDefault(p => p.PoolId == e.PoolId);
            if (tab is null)
            {
                return;
            }

            var source = _sources.FirstOrDefault(s => s.Id == e.Source).Label ?? string.Empty;
            tab.Add(source, e.Name, e.Subtitle, e.RelativePath, e.Status);
        });
    }

    // Reconcile the tabs against the current pools in place — rather than rebuilding from scratch — so
    // re-entering the Scan tab (which re-runs InitialiseAsync on every activation) keeps each tab's
    // accumulated found items and counts. Pools that vanished drop out, new ones slot in at their
    // position, and a rename updates the existing tab's label.
    private void SyncPoolTabs(IReadOnlyList<(MediaPoolId Id, string Name)> pools)
    {
        var sourceLabels = _sources.Select(s => s.Label).ToList();

        foreach (var stale in Pools.Where(tab => pools.All(p => p.Id != tab.PoolId)).ToList())
        {
            stale.PropertyChanged -= OnPoolPropertyChanged;
            Pools.Remove(stale);
        }

        for (var i = 0; i < pools.Count; i++)
        {
            var (id, name) = pools[i];
            var existing = Pools.FirstOrDefault(tab => tab.PoolId == id);
            if (existing is null)
            {
                var tab = new PoolScanTabViewModel(id, name, sourceLabels);
                tab.PropertyChanged += OnPoolPropertyChanged;
                Pools.Insert(i, tab);
            }
            else
            {
                existing.Name = name;
                var current = Pools.IndexOf(existing);
                if (current != i)
                {
                    Pools.Move(current, i);
                }
            }
        }

        if (SelectedPool is null || !Pools.Contains(SelectedPool))
        {
            SelectedPool = Pools.FirstOrDefault();
        }

        HasSelectedPool = Pools.Any(p => p.IncludeInScan);
    }

    private void OnPoolPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PoolScanTabViewModel.IncludeInScan))
        {
            HasSelectedPool = Pools.Any(p => p.IncludeInScan);
        }
    }

    // Orders the scan consumers to match the plugin tab order (Shell:PluginTabOrder, by PluginName),
    // mirroring how MediaPluginsHostViewModel orders the tabs: listed plugins first in config order,
    // then any unlisted consumers in registration order.
    private static IEnumerable<IMediaScanConsumer> OrderByTabOrder(
        List<IMediaScanConsumer> consumers, string? tabOrder)
    {
        if (tabOrder is null)
        {
            return consumers;
        }

        var remaining = consumers.ToList();
        var ordered = new List<IMediaScanConsumer>();
        foreach (var pluginName in tabOrder.Split(','))
        {
            var match = remaining.FirstOrDefault(c => c.PluginName == pluginName);
            if (match is not null)
            {
                remaining.Remove(match);
                ordered.Add(match);
            }
        }

        ordered.AddRange(remaining);
        return ordered;
    }

    // Keep the banner readable: a full scan can collect one error per unreadable file, so show a count
    // plus the first few rather than a wall of text.
    private static string FormatErrors(IReadOnlyList<string> errors)
    {
        const int maxShown = 5;
        var heading = errors.Count == 1
            ? "Scan finished with 1 problem:"
            : $"Scan finished with {errors.Count} problems:";
        var shown = string.Join("\n", errors.Take(maxShown));
        return errors.Count > maxShown
            ? $"{heading}\n{shown}\n…and {errors.Count - maxShown} more (see the log)."
            : $"{heading}\n{shown}";
    }
}