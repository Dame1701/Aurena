// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Reactive;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Extensibility;
using Aurena.Hosts.Workflows;
using Aurena.UI;
using Aurena.UI.Icons;
using Aurena.Workflow.Abstractions;
using Avalonia.Threading;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.Configuration;
using ReactiveUI;
using Serilog;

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
    // The media-library scan/artwork lane (shared with the Album tab's standalone artwork sweep, so the two are
    // mutually exclusive — no concurrent library walk or double artwork fetch). The value is unchanged ("scan").
    private static readonly WorkflowResourceKey ScanExclusiveKey = new(WorkflowResourceKeys.MediaLibraryScan);

    // The deep-analysis "time left" estimator, driven by each analysis progress tick. Owns the ETA maths and
    // this run's baseline so the arithmetic is unit-testable with a controllable clock (see ScanEtaEstimator).
    private readonly ScanEtaEstimator _eta;

    private readonly IMediaPoolService _mediaPoolService;

    // Maps a running node's logical name to its declared display, so the header's "current action" label reads
    // the node's own label ("Scan library", "Fetch artwork", …) generically — the host names no phase, and a
    // newly-contributed node's action reads correctly with no host edit.
    private readonly IWorkflowNodeRegistry _nodeRegistry;

    // Scan toggles persist as the user clicks them, so a quick second click puts a second save in the
    // air while the first is still awaiting the database. Each save reads the tab and builds its
    // MediaPool before awaiting, so overlapping them lets the save that started first land last and
    // write back state the user has already moved on from. One at a time, and each reads the tab
    // once it is its turn. Not disposed: nothing takes its AvailableWaitHandle, and the hub lives as
    // long as the shell does.
    private readonly SemaphoreSlim _persistGate = new(1, 1);
    private readonly IPoolAudioProbe _poolAudioProbe;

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
        IWorkflowNodeRegistry nodeRegistry,
        IEnumerable<IPostScanContributor> postScanContributors,
        IEnumerable<IMediaScanConsumer> consumers,
        IMediaPoolService mediaPoolService,
        IMemoryMessageBus messageBus,
        IPoolAudioProbe poolAudioProbe,
        IConfiguration configuration,
        IDispatcher dispatcher,
        Func<DateTime>? clock = null)
        : base(dispatcher, messageBus)
    {
        _workflowEngine = workflowEngine;
        _nodeRegistry = nodeRegistry;
        _poolAudioProbe = poolAudioProbe;
        _eta = new ScanEtaEstimator(clock ?? (() => DateTime.UtcNow));
        _postScanContributors = postScanContributors.ToList();
        _mediaPoolService = mediaPoolService;
        _sources = OrderByTabOrder(consumers.ToList(), configuration["Shell:PluginTabOrder"])
            .Select(c => (c.Id, c.Label))
            .ToList();

        // Start is disabled while a scan runs, and while no pool is ticked for inclusion (a scan would
        // touch nothing); cancel is available for the duration of the scan, until a cancel is in flight.
        StartScanCommand = ReactiveCommand.CreateFromTask(StartScanAsync,
            this.WhenAnyValue(x => x.IsScanning, x => x.HasSelectedPool, (scanning, hasSelected) => !scanning && hasSelected));
        CancelScanCommand = ReactiveCommand.CreateFromTask(CancelScanAsync,
            this.WhenAnyValue(x => x.IsScanning, x => x.IsCancelling, (scanning, cancelling) => scanning && !cancelling));
        OpenMediaPoolsCommand = ReactiveCommand.Create(() => messageBus.Publish(new OpenEditorRequestedEvent("MediaPools")));

        messageBus.Subscribe<MediaScanStartedEvent>(OnScanStarted);
        messageBus.Subscribe<MediaScanProgressEvent>(_ => OnUi(() => Processed++));
        messageBus.Subscribe<MediaScanPoolStartedEvent>(OnScanPoolStarted);
        messageBus.Subscribe<MediaScanItemFoundEvent>(OnItemFound);
        messageBus.Subscribe<PostScanStepPoolStartedEvent>(OnPostScanStepPoolStarted);
        messageBus.Subscribe<LoudnessGroupStartedEvent>(OnGroupStarted);
        messageBus.Subscribe<LoudnessGroupAnalysedEvent>(OnGroupAnalysed);
        messageBus.Subscribe<LoudnessGroupFailedEvent>(OnGroupFailed);
        messageBus.SubscribeAsync<MediaPoolsChangedEvent>(_ => LoadPoolsAsync());

        // The scan-pool node publishes the problems its walk hit here (it can't return them the way the old
        // awaited coordinator call did), so the banner still surfaces them.
        messageBus.Subscribe<MediaScanCompletedEvent>(OnScanCompleted);

        // The tab only *observes* its scan workflow: this projection of the engine's status stream drives the
        // scanning/cancelling affordance and holds no execution state beyond the id it is tracking.
        SubscribeOnUi<WorkflowStatusChangedEvent>(e => OnScanWorkflowStatus(e.Status));

        // The library empty-state "scan now" prompts navigate here and ask for an immediate scan.
        messageBus.Subscribe<StartMediaScanRequestedEvent>(_ => OnUi(StartScanIfIdle));

        // See AdoptInFlightScanAtStartupAsync: make the tab live for a scan already running at launch, so its
        // found list fills from launch even when the user never opens this tab.
        _ = AdoptInFlightScanAtStartupAsync();
    }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.Scan;
    public override string FriendlyName => "Scan Media";

    // The tab's plugin name doubles as the origin it stamps on (and recognises) its scan workflows. Sourced from
    // the shared constant so a job submitted elsewhere under this origin — the Album tab's manual artwork sweep —
    // is tracked here too.
    public override string PluginName => WorkflowOrigins.MediaLibraryScan;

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

    // Whether the found-list follows the scan, keeping the newest row in view as results stream in. On by
    // default; the header toggle turns it off so the user can scroll back through the finds without the
    // stream pulling their place to the bottom. Scan-wide, so it reads the same on every pool tab.
    public bool FollowScan
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(FollowScanTooltip));
        }
    } = true;

    // The header toggle's tooltip names the action a click performs, not the current state: on while
    // following, a click stops it ("Disable auto-scroll"); off, a click resumes it ("Enable auto-scroll").
    public string FollowScanTooltip => FollowScan ? "Disable auto-scroll" : "Enable auto-scroll";

    public bool IsScanning
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(IsBusy));
            // The progress readouts only make sense mid-scan, so they follow IsScanning — a cancelled,
            // stopped or finished scan hides them rather than leaving a stale bar behind.
            this.RaisePropertyChanged(nameof(ShowScanned));
            this.RaisePropertyChanged(nameof(ShowPhaseProgress));
            this.RaisePropertyChanged(nameof(ShowStarting));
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
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(ShowScanned));
            this.RaisePropertyChanged(nameof(ShowStarting));
            this.RaisePropertyChanged(nameof(ScannedPercent));
        }
    }

    public int Processed
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(ScannedPercent));
        }
    }

    // Progress of the current post-scan phase — deep loudness, artwork fetch, or any future post-scan node —
    // mirrored from that node's workflow status (CompletedItems / TotalItems), the total being the phase's whole
    // work across the scanned pools. Generic on purpose: the host reads the running node's own counts and label,
    // never naming a plugin's phase, so a new post-scan node gets a footer readout for free. The file scan keeps
    // its own bus-driven readout above; this takes over the line once a post-scan node starts reporting.
    public int PhaseTotal
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(ShowScanned));
            this.RaisePropertyChanged(nameof(ShowPhaseProgress));
            this.RaisePropertyChanged(nameof(ShowStarting));
            this.RaisePropertyChanged(nameof(PhasePercent));
        }
    }

    public int PhaseProgress
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(PhasePercent));
        }
    }

    // The present-continuous name of the current post-scan phase ("Fetching artwork", "Analysing loudness"), from
    // the running node's registry label — the caption on the footer's phase readout.
    public string PhaseLabel
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    // The footer shows one progress line at a time, and only while a scan is actually running: the file-scan count
    // while the walk runs, then the current post-scan phase's count once its node starts (the phases run in
    // sequence, so this reads as the line switching stage rather than two half-width bars). Gating on IsScanning
    // means a cancelled / stopped / finished scan hides the readout instead of leaving a stale bar.
    public bool ShowPhaseProgress => IsScanning && PhaseTotal > 0;
    public bool ShowScanned => IsScanning && Total > 0 && !ShowPhaseProgress;

    // The overall percent shown in brackets after each count, e.g. "(5%)"; empty when there's no total to
    // divide by. Clamped to 100 so a final over-count can't read past done.
    public string ScannedPercent => PercentLabel(Processed, Total);
    public string PhasePercent => PercentLabel(PhaseProgress, PhaseTotal);

    // A live estimate of the time left in the deep-analysis phase (e.g. "~4 min left"), extrapolated from this
    // run's measured throughput. Empty until there is enough measured to extrapolate, and on the file-scan phase.
    public string EtaLabel
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasEta));
        }
    } = string.Empty;

    public bool HasEta => EtaLabel.Length > 0;

    // The gap between pressing Start and the first progress event (the workflow queuing, the walk spinning
    // up) would otherwise read as nothing happening. While scanning but before any count has arrived, show a
    // "Starting…" line so the press has immediate feedback; it gives way the moment real progress lands.
    // "Starting…" only bridges the gap before any node reports — the moment a stage is named (HasCurrentAction),
    // the current-action readout takes over. Without the HasCurrentAction guard an artwork-only run (no file
    // total, no loudness total) would sit on "Starting…" for its whole duration, since neither count ever rises.
    public bool ShowStarting => IsScanning && Total == 0 && PhaseTotal == 0 && !HasCurrentAction;

    // Set at scan start to name what is starting — a file scan, or an analysis-only run.
    public string StartingMessage
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string ErrorMessage
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    // The running workflow node's own label ("Scan library", "Fetch artwork", "Analyse loudness"), shown at the
    // far right of the pool header so the user can see which stage the scan is in. Read generically from the node
    // registry as the workflow advances (see OnScanWorkflowStatus); empty when no scan is running.
    public string CurrentAction
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasCurrentAction));
            // ShowStarting hides once a stage is named, so it must re-evaluate when the action appears/clears.
            this.RaisePropertyChanged(nameof(ShowStarting));
        }
    } = string.Empty;

    public bool HasCurrentAction => CurrentAction.Length > 0;

    public ReactiveCommand<Unit, Unit> StartScanCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelScanCommand { get; }

    public ReactiveCommand<Unit, Unit> OpenMediaPoolsCommand { get; }

    // True when no pool is currently the active one for any phase — no file scan, loudness, or contributed step
    // marked active anywhere. (Active is the pool/step state the breathing animation is merely a view of.) The
    // phase bridges above use it to fall back to an approximate active pool when a phase is running but its first
    // per-pool event hasn't been seen — its spin-up window, or one missed on a resume — so activity is never
    // shown as idle mid-phase.
    private bool NoPoolIsActive =>
        Pools.All(p => !p.IsScanningFiles && !p.IsAnalysingLoudness && p.PostScanSteps.All(s => !s.IsActive));

    private static string PercentLabel(int done, int total)
        => total > 0 ? $"({Math.Min(100, done * 100 / total)}%)" : string.Empty;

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
        await RunOnUi(FocusActivelyScanningPool);
    }

    // A scan recovered at launch (a resumed loudness or artwork run) is live before the user ever opens this tab.
    // Every found-list handler routes its row through a pool tab in Pools — and Pools was loaded only on the tab's
    // first activation, so a resumed run's group/found events hit an empty Pools and were silently dropped until
    // the user finally switched here (the list then filled from that point, losing everything measured meanwhile).
    // Adopt an in-flight scan now, at construction, so the found list captures the resumed run from launch — no
    // activation needed. The pool load is paid only when a scan is actually running; with nothing in flight this is
    // a no-op and pool loading is left to the first activation, exactly as before. Fire-and-forget is safe here: its
    // only shared-state writes go to Pools through the UI dispatcher — the same serialisation domain every bus
    // handler marshals its own writes onto — so it cannot race them.
    private async Task AdoptInFlightScanAtStartupAsync()
    {
        try
        {
            var active = await _workflowEngine.GetActiveAsync();
            if (active.Any(IsOwnRunningScan))
            {
                await InitialiseAsync();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Best-effort: a failed startup adoption just falls back to loading the tab on first activation (the
            // prior behaviour) — never a crash from an unobserved fire-and-forget fault.
            Log.Error(ex, "Adopting an in-flight scan at startup failed");
        }
    }

    // A scan workflow owned by this tab (matched by origin, §18) that has not yet reached a terminal state — one
    // still running that this tab should already be reflecting.
    private bool IsOwnRunningScan(WorkflowStatusSnapshot status)
        => status.Origin == PluginName
           && status.Status is not (WorkflowStatus.Completed or WorkflowStatus.Cancelled or WorkflowStatus.Faulted);

    // On (re)entering the tab while a scan is running, jump the selection to the pool being scanned right now, so
    // switching in mid-scan lands on the live activity rather than wherever the selection was left — including
    // when the user had navigated to another pool's tab to browse its results. The actively-scanning flag is kept
    // current by the pool-started / group-started events even while the tab is hidden, so it names the right pool
    // here; when nothing is actively scanning (idle, or the brief gap before the first pool starts) the selection
    // is left untouched.
    private void FocusActivelyScanningPool()
    {
        if (IsScanning && Pools.FirstOrDefault(p => p.IsActivelyScanning) is { } active)
        {
            SelectedPool = active;
        }
    }

    private async Task LoadPoolsAsync()
    {
        var pools = await _mediaPoolService.GetAllAsync();

        // Only probe for audio where the pool has no stored loudness choice yet — a resolved default we need
        // for a brand-new tab. A pool the user has already decided on carries its own AnalyseLoudness, so we
        // skip the (potentially slow) filesystem walk for it. Probed off the UI thread.
        var hasAudio = new Dictionary<MediaPoolId, bool>();
        foreach (var pool in pools.Where(p => p.AnalyseLoudness is null))
        {
            hasAudio[pool.Id] = await _poolAudioProbe.HasAudioFilesAsync(pool.RootPath);
        }

        await RunOnUi(() =>
        {
            SyncPoolTabs(pools, hasAudio);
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

        // Each pool contributes its jobs independently: walk its files, deep-analyse its loudness, and/or run a
        // contributed post-scan step (artwork). A pool with none on (its master checkbox cleared) sits out.
        var scanPools = Pools.Where(p => p.ScanFiles).Select(p => p.PoolId).ToImmutableArray();
        var loudnessPools = Pools.Where(p => p.AnalyseLoudness).Select(p => p.PoolId).ToImmutableArray();
        var postScanNodes = BuildPostScanNodes();
        if (scanPools.Length == 0 && loudnessPools.Length == 0 && postScanNodes.Length == 0)
        {
            return;
        }

        ErrorMessage = string.Empty;
        Total = 0;
        Processed = 0;
        PhaseProgress = 0;
        PhaseTotal = 0;
        PhaseLabel = string.Empty;
        EtaLabel = string.Empty;
        CurrentAction = string.Empty;
        _eta.Reset();
        IsCancelling = false;

        // Name what's about to run so the "Starting…" line is right — a file walk (with or without a following
        // analysis) reads as a scan; a pool set only to loudness reads as an analysis.
        StartingMessage = scanPools.Length > 0 ? "Starting scan…" : "Starting analysis…";

        // Tabs are reconciled rather than rebuilt now, so clear the previous run's found items and tallies
        // here instead — otherwise a re-scan would append to them. Only the pools being walked are reset; a
        // loudness-only or sat-out pool keeps the results from its last scan (it produces no found items now).
        foreach (var pool in Pools.Where(p => p.ScanFiles))
        {
            pool.Reset();
        }

        // The analysed-track tally is this run's alone, so it clears for a loudness-only pool too — its found
        // list is deliberately kept above, but carrying the last run's track count into this one would make the
        // footer's "this run" caption a lie.
        foreach (var pool in Pools.Where(p => p is { ScanFiles: false, AnalyseLoudness: true }))
        {
            pool.ResetAnalysedTracks();
        }

        // Bring the first pool being scanned into view straight away, so pressing Start jumps to what's about
        // to happen — including an analysis-only pool, which the file-scan walk (and its per-pool follow) never
        // announces. The walk then follows along, advancing the selection as it enters each subsequent pool.
        // Breathe it now too, so the pulse begins on Start rather than only when the first pool-started / group-
        // started event lands (which lags by the workflow queue + node spin-up); the real events move it along.
        if (Pools.FirstOrDefault(p => p.IncludeInScan) is { } firstScanned)
        {
            SelectedPool = firstScanned;
            // Pulse the toggle for the job that runs first on this pool, in workflow phase order — the file scan,
            // else a contributed step (artwork runs before loudness), else the loudness pass. The real
            // pool-started / step-started / group-started events then move the pulse along.
            if (firstScanned.ScanFiles)
            {
                SetFileScanningPool(firstScanned.PoolId);
            }
            else if (firstScanned.PostScanSteps.FirstOrDefault(s => s.IsEnabled) is { } firstStep)
            {
                SetPostScanStepActive(firstStep.Id, firstScanned.PoolId);
            }
            else
            {
                SetLoudnessAnalysingPool(firstScanned.PoolId);
            }
        }

        // Submit one workflow and observe it, rather than driving the walk here. The scan-pool node runs the
        // shared directory walk (so the scan gains recovery and Workflows-tab visibility) with the artwork
        // sweep contributed after it (§12.4); the pool-loudness node runs last, after the scan has reconciled
        // the pools so freshly-found tracks are already in the store. Either half is omitted when no pool asks
        // for it. IsScanning is set now so Start disables immediately; the workflow's terminal status clears it.
        var nodes = ImmutableArray.CreateBuilder<WorkflowNodeDefinition>();
        if (scanPools.Length > 0)
        {
            nodes.Add(new WorkflowNodeDefinition(ScanPoolNodeParameters.NodeName, new ScanPoolNodeParameters(scanPools)));
        }

        // Post-scan steps follow the file walk (so a fresh scan's albums are already in the store when artwork
        // sweeps) but do not depend on it — a step enabled on a pool whose file scan is off still runs, fetching
        // for what the store already holds. Each contributor was handed only its own enabled pools.
        nodes.AddRange(postScanNodes);

        // The pool-loudness node is a generic engine node — the host names loudness (a Core capability), not
        // any plugin; the plugins contribute which tracks at run time.
        if (loudnessPools.Length > 0)
        {
            nodes.Add(new WorkflowNodeDefinition(PoolLoudnessAnalysisNodeParameters.NodeName, new PoolLoudnessAnalysisNodeParameters(loudnessPools)));
        }

        _scanWorkflowId = await _workflowEngine.SubmitAsync(new WorkflowDefinition("Scan library", nodes.ToImmutable(), ScanExclusiveKey, PluginName));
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

    // The walk has moved on to this pool: pulse its tab title, settle the others, and bring the pool into
    // view by selecting its tab, so the results stream in on screen as they are found. The coordinator walks
    // pools in sequence, so exactly one tab breathes (and is selected) at a time.
    private void OnScanPoolStarted(MediaScanPoolStartedEvent e)
    {
        OnUi(() =>
        {
            SetFileScanningPool(e.PoolId);

            if (Pools.FirstOrDefault(p => p.PoolId == e.PoolId) is { } active)
            {
                SelectedPool = active;
            }
        });
    }

    // A contributed post-scan step (artwork) has begun working on this pool: breathe its toggle and bring the
    // pool into view, so the pulse follows the work the way it does for the file walk and the loudness pass.
    private void OnPostScanStepPoolStarted(PostScanStepPoolStartedEvent e)
    {
        OnUi(() =>
        {
            SetPostScanStepActive(e.StepId, e.PoolId);

            if (Pools.FirstOrDefault(p => p.PoolId == e.PoolId) is { } active)
            {
                SelectedPool = active;
            }
        });
    }

    // The file walk has entered this pool: breathe its magnifying-glass (file-scan) toggle and settle every other
    // pulse. The phases run in sequence and the walk visits pools one at a time, so exactly one indicator pulses.
    private void SetFileScanningPool(MediaPoolId poolId)
    {
        ClearActiveScanIndicators();
        if (Pools.FirstOrDefault(p => p.PoolId == poolId) is { } pool)
        {
            pool.IsScanningFiles = true;
        }
    }

    // The deep-loudness pass is now measuring a group in this pool: breathe its waveform (loudness) toggle and
    // settle the rest.
    private void SetLoudnessAnalysingPool(MediaPoolId poolId)
    {
        ClearActiveScanIndicators();
        if (Pools.FirstOrDefault(p => p.PoolId == poolId) is { } pool)
        {
            pool.IsAnalysingLoudness = true;
        }
    }

    // A contributed post-scan step (artwork) is now working on this pool: breathe that step's toggle and settle
    // the rest. Routed by the step id the contributor declared and the pool the sweep announced, so the host
    // lights the right toggle without naming the feature. A step id / pool the tab doesn't carry is a no-op.
    private void SetPostScanStepActive(string stepId, MediaPoolId poolId)
    {
        ClearActiveScanIndicators();
        if (Pools.FirstOrDefault(p => p.PoolId == poolId)?.PostScanSteps.FirstOrDefault(s => s.Id == stepId) is { } step)
        {
            step.IsActive = true;
        }
    }

    // Stop every pool's breathing pulse — file scan, loudness and every contributed step. Called by each phase's
    // "set active" so exactly one indicator pulses at a time, and as the guaranteed backstop when the scan
    // workflow reaches a terminal state — so a cancelled scan leaves nothing breathing.
    private void ClearActiveScanIndicators()
    {
        foreach (var pool in Pools)
        {
            pool.IsScanningFiles = false;
            pool.IsAnalysingLoudness = false;
            foreach (var step in pool.PostScanSteps)
            {
                step.IsActive = false;
            }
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
                EtaLabel = string.Empty;
                CurrentAction = string.Empty;
                _eta.Reset();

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

        // Resolve the running node once: its name decides which footer readout is live (file scan vs a post-scan
        // phase), and its declared label names the current stage — both read generically from the registry, so
        // "Scan library" / "Fetch artwork" / "Analyse loudness" (and any future node) work with no host-side
        // phase names.
        var runningNode = status.CurrentNodeIndex >= 0 && status.CurrentNodeIndex < status.NodeNames.Length
            ? status.NodeNames[status.CurrentNodeIndex]
            : null;
        WorkflowNodeDisplay display = default;
        var hasDisplay = runningNode is not null && _nodeRegistry.TryGetDisplay(runningNode, out display);

        // Header: the running node's inflected label plus its completion percent. The percent is omitted until the
        // node reports an item total, so a node still building its work set reads "Scanning library…" not "(0%)".
        if (hasDisplay)
        {
            var percent = PercentLabel(status.CompletedItems, status.TotalItems);
            CurrentAction = ScanActionPhrase.ToPresentContinuous(display.Label) + "…"
                                                                                + (percent.Length > 0 ? " " + percent : string.Empty);
        }
        else
        {
            CurrentAction = string.Empty;
        }

        // Footer: mirror the current post-scan phase's progress — every running node except the file-scan walk,
        // which keeps its own bus-driven readout. Covers loudness, artwork and any future post-scan node from the
        // node's own counts + label, so the host names no plugin phase. Only when the snapshot carries a reported
        // total (TotalItems > 0): the item-less snapshot an in-flight workflow is adopted with on re-entry
        // (GetActiveAsync returns a persisted row as 0/0, unable to say how far into its node the live run is)
        // must not wipe the live counters — that reset is what made returning to the tab flash and re-climb.
        if (runningNode is not null && runningNode != ScanPoolNodeParameters.NodeName && status.TotalItems > 0)
        {
            PhaseProgress = status.CompletedItems;
            PhaseTotal = status.TotalItems;
            PhaseLabel = hasDisplay ? ScanActionPhrase.ToPresentContinuous(display.Label) : string.Empty;
            UpdatePhaseEta();
        }

        // Loudness pulse bridge: the node is running but its first group-started event hasn't landed — its
        // work-set-building window, or a resume that adopted the workflow after the transient event fired. Breathe
        // the first loudness pool so the pulse carries into analysis rather than going dark; OnGroupStarted then
        // moves it to the real pool. (The footer readout above is generic; this pulse is loudness's own.)
        if (IsLoudnessNodeRunning(status) && NoPoolIsActive
                                          && Pools.FirstOrDefault(p => p.AnalyseLoudness) is { } firstLoudness)
        {
            SetLoudnessAnalysingPool(firstLoudness.PoolId);
        }

        // Post-scan step pulse bridge: a contributed step's node (artwork) is running but no step toggle is
        // breathing — the reported case is a relaunch that adopts a resuming sweep whose per-pool started event
        // already fired before this tab subscribed, so it was never seen. Breathe the first pool with the step
        // enabled so the icon isn't dark; a later PostScanStepPoolStartedEvent corrects the pool as the re-run
        // sweep next crosses one. A step node is any running node that is neither the file-scan nor loudness node.
        else if (runningNode is not null && runningNode != ScanPoolNodeParameters.NodeName
                                         && !IsLoudnessNodeRunning(status) && NoPoolIsActive
                                         && Pools.FirstOrDefault(p => p.PostScanSteps.Any(s => s.IsEnabled)) is { } firstStepPool)
        {
            var step = firstStepPool.PostScanSteps.First(s => s.IsEnabled);
            SetPostScanStepActive(step.Id, firstStepPool.PoolId);
        }
    }

    // Refresh the current post-scan phase's ETA from this run's latest progress, then mirror it onto the bound
    // label. The maths lives in ScanEtaEstimator so it can be tested without the view-model.
    private void UpdatePhaseEta()
    {
        _eta.Update(PhaseProgress, PhaseTotal);
        EtaLabel = _eta.Label;
    }

    // Whether the loudness node is the one currently running in this workflow — used for its own per-pool pulse
    // and the "Resuming analysis…" adoption message, and the one a resume most likely sits in (it re-derives its
    // work-set before it can report any progress).
    private static bool IsLoudnessNodeRunning(WorkflowStatusSnapshot status)
        => status.CurrentNodeIndex >= 0
           && status.CurrentNodeIndex < status.NodeNames.Length
           && status.NodeNames[status.CurrentNodeIndex] == PoolLoudnessAnalysisNodeParameters.NodeName;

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

            // A scan adopted from recovery never ran StartScanAsync, so its "Starting…" line has no message.
            // Name it a resume so the footer reads as picking up an interrupted run rather than a fresh one — it
            // can sit here a while as a long loudness node re-derives its work-set before it reports progress.
            // Only when nothing has reported yet (ShowStarting); once real progress lands the readout takes over.
            if (ShowStarting && active.FirstOrDefault(s => s.Id == _scanWorkflowId) is { } adopted)
            {
                StartingMessage = IsLoudnessNodeRunning(adopted) ? "Resuming analysis…" : "Resuming scan…";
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

    // The deep-loudness pass just measured a group (an album, or a retro module): show it as an "Analysed"
    // row in its pool's tab, alongside the scanner's New / Updated rows. The event carries its own display
    // label (the producing plugin filled it), so this routes by pool exactly like a found item.
    // Deep-analysis has begun measuring a group in this pool: breathe its tab (settling the others), so the
    // pulse follows the analysis phase the way it follows the file walk — at the moment work starts, not when a
    // group finishes. The scan phase left the walked pool breathing; this moves it to where analysis is now.
    private void OnGroupStarted(LoudnessGroupStartedEvent e)
    {
        OnUi(() => SetLoudnessAnalysingPool(e.PoolId));
    }

    private void OnGroupAnalysed(LoudnessGroupAnalysedEvent e)
    {
        OnUi(() =>
        {
            Pools.FirstOrDefault(p => p.PoolId == e.PoolId)
                ?.AddAnalysedGroup(e.Source, e.Name, e.Subtitle, e.RelativePath, e.TrackCount);
        });
    }

    // The deep-loudness pass could not measure a group at all (a tune with no known length, audio that won't
    // decode). Show it as a red "Failed" row carrying the short reason, so an un-analysable item is visible in
    // its pool's tab rather than silently absent. Routed by pool exactly like an analysed group.
    private void OnGroupFailed(LoudnessGroupFailedEvent e)
    {
        OnUi(() =>
        {
            Pools.FirstOrDefault(p => p.PoolId == e.PoolId)
                ?.Add(e.Source, e.Name, e.Reason, e.RelativePath, MediaScanItemStatus.Failed);
        });
    }

    // Reconcile the tabs against the current pools in place — rather than rebuilding from scratch — so
    // re-entering the Scan tab (which re-runs InitialiseAsync on every activation) keeps each tab's
    // accumulated found items and counts. Pools that vanished drop out, new ones slot in at their
    // position, and a rename updates the existing tab's label.
    private void SyncPoolTabs(
        IReadOnlyList<MediaPool> pools, IReadOnlyDictionary<MediaPoolId, bool> hasAudio)
    {
        var sourceLabels = _sources.Select(s => s.Label).ToList();

        foreach (var stale in Pools.Where(tab => pools.All(p => p.Id != tab.PoolId)).ToList())
        {
            stale.PropertyChanged -= OnPoolPropertyChanged;
            Pools.Remove(stale);
        }

        for (var i = 0; i < pools.Count; i++)
        {
            var pool = pools[i];
            var existing = Pools.FirstOrDefault(tab => tab.PoolId == pool.Id);
            if (existing is null)
            {
                // A new tab restores the pool's stored choices: ScanFiles as saved, loudness from its saved value
                // (or the audio-based default when never chosen), and each contributed step from its saved value
                // (or the step's own default). Seed before subscribing so seeding never echoes back as a save.
                // Existing tabs are left untouched, so this never overrides a choice already on screen.
                var steps = BuildStepViewModels(pool);
                var tab = new PoolScanTabViewModel(pool.Id, pool.Name, sourceLabels, steps)
                {
                    ScanFiles = pool.ScanFiles,
                    AnalyseLoudness = pool.AnalyseLoudness ?? hasAudio.GetValueOrDefault(pool.Id),
                    LastScannedUtc = pool.LastScannedUtc
                };
                tab.PropertyChanged += OnPoolPropertyChanged;
                foreach (var step in steps)
                {
                    step.PropertyChanged += (_, e) =>
                    {
                        if (e.PropertyName == nameof(PoolScanStepViewModel.IsEnabled))
                        {
                            _ = PersistPoolSettingsAsync(tab);
                        }
                    };
                }

                Pools.Insert(i, tab);
            }
            else
            {
                existing.Name = pool.Name;
                // Refresh the stamp in place — a scan just completed republishes the pools, so the existing tab's
                // "Last scanned" picks up the new time without rebuilding (and losing its found list).
                existing.LastScannedUtc = pool.LastScannedUtc;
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
        // Persist a per-pool scan choice as the user toggles it, so it is remembered next session.
        if (sender is PoolScanTabViewModel tab && e.PropertyName is nameof(PoolScanTabViewModel.ScanFiles) or nameof(PoolScanTabViewModel.AnalyseLoudness))
        {
            _ = PersistPoolSettingsAsync(tab);
        }

        if (e.PropertyName == nameof(PoolScanTabViewModel.IncludeInScan))
        {
            HasSelectedPool = Pools.Any(p => p.IncludeInScan);
        }
    }

    // The per-pool toggles for the contributed post-scan steps, one per registered contributor, seeded to the
    // pool's stored choice or the step's own default. Resolving each descriptor's glyph name to an icon here (the
    // same one place the Workflows tab does) keeps the icon out of the abstractions contract the contributor
    // declares. Empty when no plugin contributes a step — no contributor, no toggle.
    private List<PoolScanStepViewModel> BuildStepViewModels(MediaPool pool) =>
        _postScanContributors
            .Select(c => c.Step)
            .Select(d => new PoolScanStepViewModel(
                d.Id, WorkflowNodeIcons.For(d.IconName), d.Label, d.DefaultOn,
                pool.PostScanSteps.GetValueOrDefault(d.Id, d.DefaultOn)))
            .ToList();

    // Each contributor's follow-on nodes, scoped to the pools whose toggle for that contributor's step is on.
    // The host asks each contributor to build for its enabled pools — it never names the feature, and a
    // contributor handed no enabled pool returns nothing.
    private ImmutableArray<WorkflowNodeDefinition> BuildPostScanNodes()
    {
        var builder = ImmutableArray.CreateBuilder<WorkflowNodeDefinition>();
        foreach (var contributor in _postScanContributors)
        {
            var enabledPools = Pools
                .Where(p => p.PostScanSteps.Any(s => s.Id == contributor.Step.Id && s.IsEnabled))
                .Select(p => p.PoolId)
                .ToImmutableArray();
            builder.AddRange(contributor.BuildPostScanNodes(enabledPools));
        }

        return builder.ToImmutable();
    }

    // Saves a pool's scan choices when the user toggles them. Fire-and-forget from a UI PropertyChanged is the
    // only option from a synchronous event, but it is safe here: it touches no state a bus handler mutates (it
    // only reads the tab and writes through the gated IMediaPoolService), so it does not bypass the bus's serial
    // guard. Best-effort — a failed save just means the choice isn't remembered next session, never a crash — so
    // a persistence error is swallowed rather than left to fault an untracked task.
    private async Task PersistPoolSettingsAsync(PoolScanTabViewModel tab)
    {
        await _persistGate.WaitAsync();
        try
        {
            if (_mediaPoolService.GetById(tab.PoolId) is not { } pool)
            {
                return;
            }

            var steps = tab.PostScanSteps.ToDictionary(s => s.Id, s => s.IsEnabled);
            if (pool.ScanFiles == tab.ScanFiles && pool.AnalyseLoudness == tab.AnalyseLoudness
                                                && StepsEqual(pool.PostScanSteps, steps))
            {
                return; // no change to persist (e.g. the reload echo, or seeding a tab)
            }

            // A fresh model rather than mutating the service's cached instance in place. Every field is copied
            // across — including the network descriptor (Kind/Host/ShareOrExport/Username) — because UpdateAsync
            // sets all column values from this instance, so an omitted field would be wiped, not preserved.
            await _mediaPoolService.UpdateAsync(new MediaPool
            {
                Id = pool.Id,
                Kind = pool.Kind,
                Name = pool.Name,
                RootPath = pool.RootPath,
                Host = pool.Host,
                ShareOrExport = pool.ShareOrExport,
                Username = pool.Username,
                IsDefault = pool.IsDefault,
                ScanFiles = tab.ScanFiles,
                AnalyseLoudness = tab.AnalyseLoudness,
                PostScanSteps = steps
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Remembering a scan toggle is a convenience, not correctness — don't let a save failure crash.
        }
        finally
        {
            _persistGate.Release();
        }
    }

    private static bool StepsEqual(IReadOnlyDictionary<string, bool> a, IReadOnlyDictionary<string, bool> b)
        => a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out var v) && v == kv.Value);

    // Orders the scan consumers to match the plugin tab order (Shell:PluginTabOrder, by PluginName),
    // mirroring how MediaPluginsHostViewModel orders the tabs: listed plugins first in config order,
    // then any unlisted consumers in registration order.
    private static IEnumerable<IMediaScanConsumer> OrderByTabOrder(List<IMediaScanConsumer> consumers, string? tabOrder)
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