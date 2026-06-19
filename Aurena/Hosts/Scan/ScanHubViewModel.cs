// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive;
using System.Threading;
using System.Threading.Tasks;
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

        StartScanCommand = ReactiveCommand.CreateFromTask(StartScanAsync,
            this.WhenAnyValue(x => x.IsScanning, scanning => !scanning));
        CancelScanCommand = ReactiveCommand.Create(CancelScan,
            this.WhenAnyValue(x => x.IsScanning, x => x.IsCancelling,
                (scanning, cancelling) => scanning && !cancelling));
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

    public PoolScanTabViewModel? SelectedPool
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsScanning
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsCancelling
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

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
        private set => this.RaiseAndSetIfChanged(ref field, value);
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
        if (!IsScanning)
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
            RebuildPoolTabs(pools.Select(p => (p.Id, p.Name)));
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

        ErrorMessage = string.Empty;
        Total = 0;
        Processed = 0;
        IsCancelling = false;
        IsFinalising = false;

        IsScanning = true;
        var errors = await _coordinator.ScanAsync();
        IsScanning = false;
        IsCancelling = false;
        if (errors.Count > 0)
        {
            ErrorMessage = FormatErrors(errors);
        }
    }

    private void CancelScan()
    {
        IsCancelling = true;
        _coordinator.Cancel();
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

    private void RebuildPoolTabs(IEnumerable<(MediaPoolId Id, string Name)> pools)
    {
        Pools.Clear();
        var sourceLabels = _sources.Select(s => s.Label).ToList();
        foreach (var (id, name) in pools)
        {
            Pools.Add(new PoolScanTabViewModel(id, name, sourceLabels));
        }

        SelectedPool = Pools.FirstOrDefault();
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
