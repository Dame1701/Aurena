// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Reactive;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Aurena.UI.Icons;
using Aurena.UI.Threading;
using Avalonia.Threading;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.Configuration;
using ReactiveUI;

namespace Aurena.Hosts.Scan;

// The unified Scan tab. Drives one library scan across every registered IMediaScanConsumer via the
// MediaScanCoordinator (a single directory walk), and renders what each media pool turned up in its
// own tab. The plugins still own their persistence; this is purely orchestration + presentation.
internal sealed class ScanHubViewModel : MediaPluginViewModel
{
    private readonly MediaScanCoordinator _coordinator;
    private readonly IDispatcher _dispatcher;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;

    // Each registered scan consumer: its library id (to route found items) and its display label (to
    // seed each pool's per-source tallies). Ordered to match the plugin tab order (Shell:PluginTabOrder)
    // so the tallies read in the same order as the tabs. A new scanning plugin shows up automatically.
    private readonly IReadOnlyList<(MediaLibraryId Id, string Label)> _sources;

    public ScanHubViewModel(
        MediaScanCoordinator coordinator,
        IEnumerable<IMediaScanConsumer> consumers,
        IMediaPoolService mediaPoolService,
        IMemoryMessageBus messageBus,
        IConfiguration configuration,
        IDispatcher dispatcher)
    {
        _coordinator = coordinator;
        _mediaPoolService = mediaPoolService;
        _messageBus = messageBus;
        _dispatcher = dispatcher;
        _sources = OrderByTabOrder(consumers.ToList(), configuration["Shell:PluginTabOrder"])
            .Select(c => (c.Id, c.Label))
            .ToList();

        // Start is disabled while either phase runs (the walk or the finalising sweep), and while no
        // pool is ticked for inclusion (a scan would touch nothing); cancel is available throughout
        // both phases, until a cancel is already in flight.
        StartScanCommand = ReactiveCommand.CreateFromTask(StartScanAsync,
            this.WhenAnyValue(x => x.IsScanning, x => x.IsFinalising, x => x.HasSelectedPool,
                (scanning, finalising, hasSelected) => !scanning && !finalising && hasSelected));
        CancelScanCommand = ReactiveCommand.Create(CancelScan,
            this.WhenAnyValue(x => x.IsScanning, x => x.IsFinalising, x => x.IsCancelling,
                (scanning, finalising, cancelling) => (scanning || finalising) && !cancelling));
        OpenMediaPoolsCommand = ReactiveCommand.Create(() =>
            _messageBus.Publish(new OpenEditorRequestedEvent("MediaPools")));

        _messageBus.Subscribe<MediaScanStartedEvent>(OnScanStarted);
        _messageBus.Subscribe<MediaScanProgressEvent>(_ => _dispatcher.Post(() => Processed++));
        _messageBus.Subscribe<MediaScanItemFoundEvent>(OnItemFound);
        _messageBus.Subscribe<MediaScanPostProcessProgressEvent>(OnPostProcess);
        _messageBus.SubscribeAsync<MediaPoolsChangedEvent>(_ => LoadPoolsAsync());

        // The library empty-state "scan now" prompts navigate here and ask for an immediate scan.
        _messageBus.Subscribe<StartMediaScanRequestedEvent>(_ => _dispatcher.Post(StartScanIfIdle));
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

    // True while either phase is running — the walk or the finalising sweep. Drives the shared cancel
    // button's visibility so one control covers both.
    public bool IsBusy => IsScanning || IsFinalising;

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

    // The post-scan finalising phase (e.g. the album artwork sweep), shown independently of the main
    // scan progress so the user sees the library is still settling after the walk finishes.
    public bool IsFinalising
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(IsBusy));
        }
    }

    public string FinaliseLabel
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public int FinaliseCurrent
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int FinaliseTotal
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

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
        if (!IsScanning && !IsFinalising && HasSelectedPool)
        {
            StartScanCommand.Execute().Subscribe();
        }
    }

    // Show the pool tabs as soon as the tab is opened (and keep them current as pools are added or
    // removed), so the user sees what will be scanned before pressing Start.
    protected override async Task InitialiseAsync()
    {
        await LoadPoolsAsync();
    }

    private async Task LoadPoolsAsync()
    {
        var pools = await _mediaPoolService.GetAllAsync();
        await _dispatcher.InvokeAsync(() =>
        {
            SyncPoolTabs(pools.Select(p => (p.Id, p.Name)).ToList());
            HasMediaPool = pools.Count > 0;
        });
    }

    // The pool tabs are built up front; the coordinator offloads the actual walk to a background
    // thread, so awaiting it here never blocks the UI.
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
        IsFinalising = false;

        // Tabs are reconciled rather than rebuilt now, so clear the previous run's found items and
        // tallies here instead — otherwise a re-scan would append to them. Only the included pools are
        // reset, so a deselected pool keeps the results from its last scan.
        foreach (var pool in includedPools)
        {
            pool.Reset();
        }

        // Reset the scan state in a finally so an unexpected throw from the coordinator can never leave
        // the tab stuck "scanning" — disabled start, dead cancel — with no way out. The finalising
        // phase is reset by its own completion event (the owning plugin always publishes one).
        IsScanning = true;
        try
        {
            var errors = await _coordinator.ScanAsync(includedPools.Select(p => p.PoolId).ToList());
            if (errors.Count > 0)
            {
                ErrorMessage = FormatErrors(errors);
            }
        }
        finally
        {
            IsScanning = false;
            IsCancelling = false;
        }
    }

    // One cancel for both phases: stop the walk (a no-op if it already finished) and ask whoever owns
    // the finalising sweep to stop too. The owning plugin closes the phase out with its completion
    // event, which clears IsCancelling.
    private void CancelScan()
    {
        IsCancelling = true;
        _coordinator.Cancel();
        _messageBus.Publish(new CancelMediaScanPostProcessRequestedEvent());
    }

    private void OnScanStarted(MediaScanStartedEvent e)
    {
        _dispatcher.Post(() =>
        {
            Total = e.Total;
            Processed = 0;
        });
    }

    private void OnItemFound(MediaScanItemFoundEvent e)
    {
        _dispatcher.Post(() =>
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

    private void OnPostProcess(MediaScanPostProcessProgressEvent e)
    {
        _dispatcher.Post(() =>
        {
            if (e.Complete)
            {
                IsFinalising = false;
                IsCancelling = false;
                FinaliseLabel = string.Empty;
                FinaliseCurrent = 0;
                FinaliseTotal = 0;
                return;
            }

            IsFinalising = true;
            FinaliseLabel = e.Label;
            FinaliseCurrent = e.Current;
            FinaliseTotal = e.Total;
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