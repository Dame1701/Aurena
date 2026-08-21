// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Extensibility;
using Aurena.Hosts.Scan;
using Aurena.UI;
using Aurena.Workflow.Abstractions;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.Configuration;
using NSubstitute;

namespace Aurena.Tests.UI;

// The Scan hub renders one tab per media pool and reacts to the coordinator's scan events, marshalled
// onto the UI thread via IDispatcher (ImmediateDispatcher runs them inline). These tests drive it
// through a synchronous bus and assert the observable routing: found items land in the right pool tab
// tagged by source + status, progress aggregates, and the finalising region tracks post-scan work.
public sealed class ScanHubViewModelTests
{
    private readonly IPoolAudioProbe _audioProbe = Substitute.For<IPoolAudioProbe>();
    private readonly SyncBus _bus = new();
    private readonly IWorkflowEngine _engine = Substitute.For<IWorkflowEngine>();
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly MediaPool _poolA = new()
    {
        Id = MediaPoolId.Generate(),
        Name = "Pool A",
        RootPath = "/a"
    };
    private readonly MediaPool _poolB = new()
    {
        Id = MediaPoolId.Generate(),
        Name = "Pool B",
        RootPath = "/b"
    };
    private readonly WorkflowId _scanId = WorkflowId.Generate();

    // A controllable clock for the ETA maths — tests advance it between status ticks.
    private DateTime _now = new(2026, 8, 7, 12, 0, 0, DateTimeKind.Utc);

    private ScanHubViewModel CreateViewModel(
        string? tabOrder = null, params IPostScanContributor[] contributors)
    {
        _mediaPool.GetAllAsync().Returns([_poolA, _poolB]);
        _mediaPool.GetById(_poolA.Id).Returns(_poolA);
        _mediaPool.GetById(_poolB.Id).Returns(_poolB);
        _engine.SubmitAsync(Arg.Any<WorkflowDefinition>(), Arg.Any<CancellationToken>()).Returns(_scanId);
        _engine.GetActiveAsync(Arg.Any<CancellationToken>()).Returns([]);
        _audioProbe.HasAudioFilesAsync(Arg.Any<string>()).Returns(false); // no audio unless a test opts in
        var consumers = new[]
        {
            TestData.Consumer(MediaLibraryIds.AlbumMediaLibraryId, "Albums"),
            TestData.Consumer(MediaLibraryIds.RetroMediaLibraryId, "Retro")
        };
        return new ScanHubViewModel(
            _engine, contributors, consumers, _mediaPool, _bus, _audioProbe, Config(tabOrder),
            new ImmediateDispatcher(), () => _now);
    }

    private WorkflowStatusSnapshot LoudnessStatus(int completed, int total) =>
        new(_scanId, "Scan library", "Scan",
            [PoolLoudnessAnalysisNodeParameters.NodeName], 0, 0, completed, total, "Analysing",
            WorkflowStatus.Running);

    private static IConfiguration Config(string? tabOrder)
    {
        var config = Substitute.For<IConfiguration>();
        config["Shell:PluginTabOrder"].Returns(tabOrder);
        return config;
    }

    // The hub builds its pool tabs when a scan starts; this mirrors that without running a real walk.
    private void StartScan(ScanHubViewModel vm)
    {
        vm.StartScanCommand.Execute().Subscribe();
    }

    [Fact]
    public void ScanStarted_SetsTotal_AndResetsProcessed()
    {
        var vm = CreateViewModel();

        _bus.Publish(new MediaScanStartedEvent(57));

        Assert.Equal(57, vm.Total);
        Assert.Equal(0, vm.Processed);
    }

    [Fact]
    public void ProgressEvents_IncrementProcessed()
    {
        var vm = CreateViewModel();

        _bus.Publish(new MediaScanProgressEvent());
        _bus.Publish(new MediaScanProgressEvent());

        Assert.Equal(2, vm.Processed);
    }

    [Fact]
    public void ItemFound_LandsInTheMatchingPoolTab_TaggedBySourceAndStatus()
    {
        var vm = CreateViewModel();
        StartScan(vm);

        _bus.Publish(new MediaScanItemFoundEvent(
            MediaLibraryIds.AlbumMediaLibraryId, _poolB.Id, "DSOTM", "Pink Floyd", "Floyd/DSOTM",
            MediaScanItemStatus.Added));

        var tabA = vm.Pools.Single(p => p.PoolId == _poolA.Id);
        var tabB = vm.Pools.Single(p => p.PoolId == _poolB.Id);
        Assert.Empty(tabA.Items);
        var item = Assert.Single(tabB.Items);
        Assert.Equal("Albums", item.Source);
        Assert.Equal("DSOTM", item.Name);
        Assert.Equal(MediaScanItemStatus.Added, item.Status);
        Assert.Equal(1, tabB.FoundCount);

        // The per-source tally for that pool reflects the find; the other source stays at zero.
        Assert.Equal(1, tabB.SourceCounts.Single(s => s.Label == "Albums").Count);
        Assert.Equal(0, tabB.SourceCounts.Single(s => s.Label == "Retro").Count);
        Assert.Equal(0, tabA.SourceCounts.Single(s => s.Label == "Albums").Count);
    }

    [Fact]
    public void EachPoolTab_SeedsOneTallyPerRegisteredSource()
    {
        var vm = CreateViewModel();

        StartScan(vm);

        // Two consumers registered → every pool tab carries both tallies, in registration order, so a
        // new scanning plugin would surface its own tally automatically.
        Assert.All(vm.Pools, tab =>
            Assert.Equal(["Albums", "Retro"], tab.SourceCounts.Select(s => s.Label)));
    }

    [Fact]
    public void GroupAnalysed_LandsInItsPoolTab_AsAnAnalysedRow_WithoutInflatingTheFoundTally()
    {
        var vm = CreateViewModel();
        StartScan(vm);

        _bus.Publish(new LoudnessGroupAnalysedEvent(
            _poolB.Id, "Albums", "Abbey Road", "The Beatles", "Beatles/Abbey Road"));

        var tabB = vm.Pools.Single(p => p.PoolId == _poolB.Id);
        var item = Assert.Single(tabB.Items);
        Assert.Equal("Abbey Road", item.Name);
        Assert.Equal(MediaScanItemStatus.Analysed, item.Status);
        // The Analysed row shows, but the "found" tally counts only scanned (New/Updated) items.
        Assert.Equal(0, tabB.SourceCounts.Single(s => s.Label == "Albums").Count);
    }

    [Fact]
    public void ItemFound_ForUnknownPool_IsIgnored()
    {
        var vm = CreateViewModel();
        StartScan(vm);

        _bus.Publish(new MediaScanItemFoundEvent(
            MediaLibraryIds.RetroMediaLibraryId, MediaPoolId.Generate(), "Ghost", "", "x",
            MediaScanItemStatus.Updated));

        Assert.All(vm.Pools, tab => Assert.Empty(tab.Items));
    }

    [Fact]
    public void StartMediaScanRequested_KicksOffScan_OnceTabsAreLoaded()
    {
        // Arrange — navigating to the Scan tab activates it, which loads the pool tabs (and so selects a
        // pool). The library empty-state "scan now" prompt fires the request after navigating here.
        var vm = CreateViewModel();
        vm.Activator.Activate();

        // Act
        _bus.Publish(new StartMediaScanRequestedEvent());

        // Assert — the request found a selected pool, so it could kick the scan off without faulting the
        // gated Start command, and the pools are shown ready to scan.
        Assert.True(vm.HasMediaPool);
        Assert.Equal([_poolA.Id, _poolB.Id], vm.Pools.Select(p => p.PoolId));
    }

    [Fact]
    public void Start_BuildsOnePoolTabPerPool_AndFlagsMediaPoolPresent()
    {
        var vm = CreateViewModel();

        StartScan(vm);

        Assert.Equal([_poolA.Id, _poolB.Id], vm.Pools.Select(p => p.PoolId));
        Assert.Equal(vm.Pools[0], vm.SelectedPool);
        Assert.True(vm.HasMediaPool);
    }

    [Fact]
    public void NoMediaPools_LeavesHasMediaPoolFalse_AndBuildsNoTabs()
    {
        // Arrange — a configuration with no pools.
        _mediaPool.GetAllAsync().Returns([]);
        var vm = new ScanHubViewModel(
            _engine, [],
            [TestData.Consumer(MediaLibraryIds.AlbumMediaLibraryId, "Albums")],
            _mediaPool, _bus, _audioProbe, Config(null), new ImmediateDispatcher());

        // Act — pressing scan with no pools must not build tabs or claim a pool exists.
        vm.StartScanCommand.Execute().Subscribe();

        // Assert
        Assert.False(vm.HasMediaPool);
        Assert.Empty(vm.Pools);
    }

    [Fact]
    public void SourceTallies_FollowPluginTabOrder()
    {
        // Arrange — consumers registered Albums-then-Retro, but the tab order lists Retro first.
        var vm = CreateViewModel(tabOrder: "Podcasts,Retro,Albums");

        // Act
        StartScan(vm);

        // Assert — the tallies are reordered to match the tab order (unlisted "Podcasts" is ignored).
        Assert.All(vm.Pools, tab =>
            Assert.Equal(["Retro", "Albums"], tab.SourceCounts.Select(s => s.Label)));
    }

    // ── Submit + observe ────────────────────────────────────────────────────────────────────────
    // The hub no longer drives the walk: it submits a scan workflow and watches the engine's status stream.
    // These pin the workflow it builds, and that its scanning/cancelling affordance tracks that workflow.

    [Fact]
    public void Start_SubmitsAScanWorkflow_LedByTheScanNode_ExclusiveAndAttributed()
    {
        var vm = CreateViewModel();

        StartScan(vm);

        _engine.Received(1).SubmitAsync(
            Arg.Is<WorkflowDefinition>(d =>
                d.Origin == "Scan" &&
                d.ExclusiveKey == new WorkflowResourceKey("scan") &&
                d.Nodes[0].LogicalName == ScanPoolNodeParameters.NodeName),
            Arg.Any<CancellationToken>());
        Assert.True(vm.IsScanning);
    }

    [Fact]
    public void Start_AppendsContributedFollowOnNodes_AfterTheScanNode()
    {
        // A plugin contributes its post-scan work (the album artwork sweep). The host never names it — it
        // just appends whatever contributors return after the scan node.
        var contributor = Substitute.For<IPostScanContributor>();
        contributor.BuildPostScanNodes(Arg.Any<ImmutableArray<MediaPoolId>>()).Returns(
            ImmutableArray.Create(new WorkflowNodeDefinition("artwork-scan", new FakeParameters())));
        var vm = CreateViewModel(contributors: contributor);

        StartScan(vm);

        // Artwork follows the scan node immediately (a trailing loudness node may come after — the default
        // scan analyses loudness too — so this pins order, not the total count).
        _engine.Received(1).SubmitAsync(
            Arg.Is<WorkflowDefinition>(d =>
                d.Nodes[0].LogicalName == ScanPoolNodeParameters.NodeName &&
                d.Nodes[1].LogicalName == "artwork-scan"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Start_ScopesContributedFollowOnNodes_ToOnlyTheScannedPools()
    {
        // Pool B sits out this run (its file scan is off), so the follow-on artwork sweep must be handed only
        // Pool A — a partial scan must never fetch art for a pool it never walked.
        _poolB.ScanFiles = false;
        var contributor = Substitute.For<IPostScanContributor>();
        contributor.BuildPostScanNodes(Arg.Any<ImmutableArray<MediaPoolId>>()).Returns(ImmutableArray<WorkflowNodeDefinition>.Empty);
        var vm = CreateViewModel(contributors: contributor);

        StartScan(vm);

        contributor.Received(1).BuildPostScanNodes(
            Arg.Is<ImmutableArray<MediaPoolId>>(ids => ids.Length == 1 && ids[0] == _poolA.Id));
    }

    [Fact]
    public void AnAudioPool_DefaultsDeepLoudnessOn_WhileANonAudioPoolStaysOff()
    {
        // Pool A holds audio, Pool B does not; the probe drives which pool's tab defaults loudness on.
        // Configured after CreateViewModel so these specific results win over its Arg.Any default.
        var vm = CreateViewModel();
        _audioProbe.HasAudioFilesAsync(_poolA.RootPath).Returns(true);
        _audioProbe.HasAudioFilesAsync(_poolB.RootPath).Returns(false);

        vm.Activator.Activate(); // loads the pool tabs

        Assert.True(vm.Pools.Single(p => p.PoolId == _poolA.Id).AnalyseLoudness);
        Assert.False(vm.Pools.Single(p => p.PoolId == _poolB.Id).AnalyseLoudness);
        // The file scan is on regardless, so both pools are still included.
        Assert.True(vm.Pools.Single(p => p.PoolId == _poolA.Id).ScanFiles);
    }

    [Fact]
    public void ANewTab_RestoresThePoolsStoredScanChoices()
    {
        // Pool B was saved as "scan off, loudness on"; the tab must come up reflecting that, not the defaults.
        _poolB.ScanFiles = false;
        _poolB.AnalyseLoudness = true;
        var vm = CreateViewModel();

        vm.Activator.Activate();

        var tabB = vm.Pools.Single(p => p.PoolId == _poolB.Id);
        Assert.False(tabB.ScanFiles);
        Assert.True(tabB.AnalyseLoudness);
    }

    [Fact]
    public void TogglingAPoolsScanChoice_PersistsItThroughTheMediaPoolService()
    {
        var vm = CreateViewModel();
        vm.Activator.Activate(); // seeds the tabs (no save — seeding happens before the tab is subscribed)

        vm.Pools.Single(p => p.PoolId == _poolA.Id).AnalyseLoudness = true;

        // The choice is written back so it is remembered next session, carrying the new loudness value.
        _mediaPool.Received(1).UpdateAsync(Arg.Is<MediaPool>(p => p.Id == _poolA.Id && p.AnalyseLoudness == true));
    }

    [Fact]
    public void Start_AppendsLoudnessNode_Last_ScopedToPoolsWithLoudnessOn()
    {
        // Building the tabs first (activation loads them), so the per-pool job choice is set before Start —
        // the reconcile on Start keeps the existing tab and its toggles. Loudness is opt-in (off by default),
        // so turn it on for pool B only.
        var vm = CreateViewModel();
        vm.Activator.Activate();
        vm.Pools.Single(p => p.PoolId == _poolB.Id).AnalyseLoudness = true;

        StartScan(vm);

        // The loudness node runs last, scoped to just the pools with loudness on. The host names the generic
        // engine node, never a plugin — the pools are all that cross the boundary.
        _engine.Received(1).SubmitAsync(
            Arg.Is<WorkflowDefinition>(d =>
                d.Nodes[d.Nodes.Length - 1].LogicalName == PoolLoudnessAnalysisNodeParameters.NodeName &&
                ((PoolLoudnessAnalysisNodeParameters)d.Nodes[d.Nodes.Length - 1].Parameters).Pools.Length == 1 &&
                ((PoolLoudnessAnalysisNodeParameters)d.Nodes[d.Nodes.Length - 1].Parameters).Pools[0] == _poolB.Id),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Start_AppendsNoLoudnessNode_WhenLoudnessIsOffOnEveryPool()
    {
        var vm = CreateViewModel();
        vm.Activator.Activate();
        foreach (var pool in vm.Pools)
        {
            pool.AnalyseLoudness = false;
        }

        StartScan(vm);

        // Loudness off everywhere → the scan carries no loudness node (the files are still walked).
        _engine.Received(1).SubmitAsync(
            Arg.Is<WorkflowDefinition>(d =>
                d.Nodes.All(n => n.LogicalName != PoolLoudnessAnalysisNodeParameters.NodeName)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Start_OmitsTheScanNode_WhenNoPoolIsWalked_ButStillRunsLoudness()
    {
        // A loudness-only run: every pool has its file scan turned off but loudness turned on — re-analyse the
        // library's loudness without re-walking the files. The workflow carries only the loudness node.
        var vm = CreateViewModel();
        vm.Activator.Activate();
        foreach (var pool in vm.Pools)
        {
            pool.ScanFiles = false;
            pool.AnalyseLoudness = true;
        }

        StartScan(vm);

        _engine.Received(1).SubmitAsync(
            Arg.Is<WorkflowDefinition>(d =>
                d.Nodes.All(n => n.LogicalName != ScanPoolNodeParameters.NodeName) &&
                d.Nodes.Any(n => n.LogicalName == PoolLoudnessAnalysisNodeParameters.NodeName)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void LoudnessNodeProgress_DrivesTheAnalysedReadout_AndTakesOverFromScanned()
    {
        var vm = CreateViewModel();
        StartScan(vm);

        // A running status whose current node is the pool-loudness node carries the analysed item counts.
        _bus.Publish(new WorkflowStatusChangedEvent(new WorkflowStatusSnapshot(
            _scanId, "Scan library", "Scan",
            [PoolLoudnessAnalysisNodeParameters.NodeName], 0, 0.15, 30, 200, "Analysing", WorkflowStatus.Running)));

        Assert.Equal(30, vm.Analysed);
        Assert.Equal(200, vm.AnalysedTotal);
        Assert.True(vm.ShowAnalysed);
        Assert.False(vm.ShowScanned); // the analysed line takes over the footer
    }

    [Fact]
    public void ReturningToTheTab_DuringAnInFlightAnalysis_KeepsTheLiveProgress_NoResumeFlash()
    {
        // A loudness analysis is running and the status stream has reported real progress.
        var vm = CreateViewModel();
        StartScan(vm);
        _bus.Publish(new WorkflowStatusChangedEvent(new WorkflowStatusSnapshot(
            _scanId, "Scan library", "Scan",
            [PoolLoudnessAnalysisNodeParameters.NodeName], 0, 0.15, 30, 200, "Analysing", WorkflowStatus.Running)));
        Assert.Equal(30, vm.Analysed);
        Assert.Equal(200, vm.AnalysedTotal);

        // Switching away and back re-activates the tab, which adopts in-flight workflows. The engine's adopted
        // snapshot is item-less (a persisted row can't say how far into its node the live run is — it comes back
        // with 0/0), so adopting it must NOT wipe the live progress already on screen and flash "Resuming
        // analysis…". It should read as ongoing.
        _engine.GetActiveAsync(Arg.Any<CancellationToken>()).Returns(ImmutableArray.Create(
            new WorkflowStatusSnapshot(
                _scanId, "Scan library", "Scan",
                [PoolLoudnessAnalysisNodeParameters.NodeName], 0, 0, 0, 0, null, WorkflowStatus.Running)));

        vm.Activator.Activate();

        Assert.Equal(30, vm.Analysed);
        Assert.Equal(200, vm.AnalysedTotal);
        Assert.True(vm.ShowAnalysed);
        Assert.False(vm.ShowStarting);
    }

    [Fact]
    public void AnalysisEta_IsBlankAtTheBaseline_ThenShowsTimeLeftOnceThroughputIsMeasured()
    {
        var vm = CreateViewModel();
        StartScan(vm);

        // First analysis report is the resume baseline (60/100). Nothing has been measured this run yet, so
        // there is no throughput to extrapolate — no estimate.
        _bus.Publish(new WorkflowStatusChangedEvent(LoudnessStatus(60, 100)));
        Assert.False(vm.HasEta);
        Assert.Equal(string.Empty, vm.EtaLabel);

        // 10s later, 5 more tracks are done (65/100) → 2s/track; 35 remain → ~70s → "~1 min left".
        _now = _now.AddSeconds(10);
        _bus.Publish(new WorkflowStatusChangedEvent(LoudnessStatus(65, 100)));

        Assert.True(vm.HasEta);
        Assert.Equal("~1 min left", vm.EtaLabel);
    }

    [Fact]
    public void AnalysisEta_Clears_WhenTheScanReachesATerminalState()
    {
        var vm = CreateViewModel();
        StartScan(vm);
        _bus.Publish(new WorkflowStatusChangedEvent(LoudnessStatus(60, 100)));
        _now = _now.AddSeconds(10);
        _bus.Publish(new WorkflowStatusChangedEvent(LoudnessStatus(65, 100)));
        Assert.True(vm.HasEta);

        _bus.Publish(new WorkflowStatusChangedEvent(Status(_scanId, WorkflowStatus.Completed)));

        Assert.False(vm.HasEta);
    }

    [Fact]
    public void Start_ShowsAStartingMessage_UntilTheFirstProgressArrives()
    {
        var vm = CreateViewModel();

        StartScan(vm);

        // Immediately after Start, before any progress event, the "Starting…" line stands in.
        Assert.True(vm.ShowStarting);
        Assert.Equal("Starting scan…", vm.StartingMessage);
        Assert.False(vm.ShowScanned);

        // The first scan count arrives → the starting line gives way to the real progress.
        _bus.Publish(new MediaScanStartedEvent(50));

        Assert.False(vm.ShowStarting);
        Assert.True(vm.ShowScanned);
    }

    [Fact]
    public void Start_AnalysisOnly_ShowsStartingAnalysisMessage()
    {
        var vm = CreateViewModel();
        vm.Activator.Activate();
        vm.Pools.Single(p => p.PoolId == _poolA.Id).ScanFiles = false;
        var poolB = vm.Pools.Single(p => p.PoolId == _poolB.Id);
        poolB.ScanFiles = false;
        poolB.AnalyseLoudness = true; // nothing walks; only loudness runs

        StartScan(vm);

        Assert.True(vm.ShowStarting);
        Assert.Equal("Starting analysis…", vm.StartingMessage);
    }

    [Fact]
    public void ScannedPercent_TracksProgressAsABracketedPercentage()
    {
        var vm = CreateViewModel();

        Assert.Equal(string.Empty, vm.ScannedPercent); // no total yet

        _bus.Publish(new MediaScanStartedEvent(200));
        _bus.Publish(new MediaScanProgressEvent());
        _bus.Publish(new MediaScanProgressEvent()); // 2 / 200 → 1%

        Assert.Equal("(1%)", vm.ScannedPercent);
    }

    [Fact]
    public void CancellingTheScan_HidesTheProgressReadout()
    {
        var vm = CreateViewModel();
        StartScan(vm);
        _bus.Publish(new MediaScanStartedEvent(50));
        Assert.True(vm.ShowScanned); // progress visible while scanning

        _bus.Publish(new WorkflowStatusChangedEvent(Status(_scanId, WorkflowStatus.Cancelled)));

        Assert.False(vm.ShowScanned);
        Assert.False(vm.ShowAnalysed);
    }

    [Fact]
    public void TerminalStatusForTheTrackedScan_ClearsTheScanningAffordance()
    {
        var vm = CreateViewModel();
        StartScan(vm);
        Assert.True(vm.IsScanning);

        _bus.Publish(new WorkflowStatusChangedEvent(Status(_scanId, WorkflowStatus.Completed)));

        Assert.False(vm.IsScanning);
    }

    [Fact]
    public void AnotherWorkflowsStatus_DoesNotTouchTheScanningAffordance()
    {
        var vm = CreateViewModel();

        // A workflow from another tab (different origin) must never light the Scan tab's affordance.
        _bus.Publish(new WorkflowStatusChangedEvent(
            new WorkflowStatusSnapshot(
                WorkflowId.Generate(), "Album artwork", "Albums", ["artwork-scan"], 0, 0, 0, 0, null,
                WorkflowStatus.Running)));

        Assert.False(vm.IsScanning);
    }

    [Fact]
    public void Cancel_RequestsCancellationOfTheTrackedScanWorkflow()
    {
        var vm = CreateViewModel();
        StartScan(vm);

        vm.CancelScanCommand.Execute().Subscribe();

        _engine.Received(1).CancelAsync(_scanId, Arg.Any<CancellationToken>());
        Assert.True(vm.IsCancelling);
    }

    // ── Active-pool breathing indicator ─────────────────────────────────────────────────────────
    // The tab title of the pool currently being walked breathes; it settles when the walk moves on, when
    // the scan completes, and — the requirement the user called out — when the scan is cancelled.

    [Fact]
    public void PoolStarted_BreathesThatTab_AndSettlesTheOthers()
    {
        var vm = CreateViewModel();
        StartScan(vm);
        var tabA = vm.Pools.Single(p => p.PoolId == _poolA.Id);
        var tabB = vm.Pools.Single(p => p.PoolId == _poolB.Id);

        _bus.Publish(new MediaScanPoolStartedEvent(_poolB.Id));

        Assert.False(tabA.IsActivelyScanning);
        Assert.True(tabB.IsActivelyScanning);

        // The walk moves on to A: exactly one tab breathes at a time, so B settles as A lights.
        _bus.Publish(new MediaScanPoolStartedEvent(_poolA.Id));

        Assert.True(tabA.IsActivelyScanning);
        Assert.False(tabB.IsActivelyScanning);
    }

    [Fact]
    public void Start_ImmediatelyBreathesTheFirstPool_SoThePulseDoesNotLagThePress()
    {
        var vm = CreateViewModel();

        StartScan(vm);

        // Breathing begins on Start — not only when the first pool-started event lands, which trails the
        // workflow queue + node spin-up.
        Assert.True(vm.Pools.Single(p => p.PoolId == _poolA.Id).IsActivelyScanning);
    }

    [Fact]
    public void LoudnessNodeRunning_BreathesTheFirstLoudnessPool_WhileNothingElseIs()
    {
        var vm = CreateViewModel();
        vm.Activator.Activate();
        vm.Pools.Single(p => p.PoolId == _poolB.Id).AnalyseLoudness = true;
        StartScan(vm);

        // The file walk finished and settled every tab; the loudness node is now in its work-set-building window
        // (running, but no group has started, so no items yet).
        _bus.Publish(new MediaScanCompletedEvent([]));
        Assert.All(vm.Pools, p => Assert.False(p.IsActivelyScanning));

        _bus.Publish(new WorkflowStatusChangedEvent(LoudnessStatus(0, 0)));

        // The pulse carries into the analysis phase on the first loudness pool, rather than going dark until the
        // first group starts.
        Assert.True(vm.Pools.Single(p => p.PoolId == _poolB.Id).IsActivelyScanning);
    }

    [Fact]
    public void GroupStarted_BreathesItsPoolTab_SoAnalysisShowsWhereItIsNow()
    {
        var vm = CreateViewModel();
        StartScan(vm);
        var tabA = vm.Pools.Single(p => p.PoolId == _poolA.Id);
        var tabB = vm.Pools.Single(p => p.PoolId == _poolB.Id);

        // The file walk left pool A breathing; then deep-analysis begins a group in pool B.
        _bus.Publish(new MediaScanPoolStartedEvent(_poolA.Id));
        Assert.True(tabA.IsActivelyScanning);

        _bus.Publish(new LoudnessGroupStartedEvent(_poolB.Id));

        // The pulse moves to the pool being analysed now — the moment measurement begins, not when it ends —
        // and only one tab breathes at a time.
        Assert.False(tabA.IsActivelyScanning);
        Assert.True(tabB.IsActivelyScanning);
    }

    [Fact]
    public void GroupAnalysed_DoesNotItselfDriveTheBreathingPulse()
    {
        // Breathing is driven by the started signal, not completion — a finished group must not re-light a tab
        // (the run may already have moved the pulse to the next group's pool).
        var vm = CreateViewModel();
        StartScan(vm);
        var tabB = vm.Pools.Single(p => p.PoolId == _poolB.Id);

        _bus.Publish(new LoudnessGroupAnalysedEvent(
            _poolB.Id, "Albums", "Abbey Road", "The Beatles", "Beatles/Abbey Road"));

        Assert.False(tabB.IsActivelyScanning);
        Assert.Single(tabB.Items); // the row still lands
    }

    [Fact]
    public void Start_SelectsTheFirstScannedPool_EvenWhenItIsAnalysisOnly()
    {
        // Only pool B is included, and analysis-only (no file walk → no per-pool started event). Pressing
        // Start must still jump to it rather than leaving the selection on pool A.
        var vm = CreateViewModel();
        vm.Activator.Activate();
        var poolA = vm.Pools.Single(p => p.PoolId == _poolA.Id);
        poolA.ScanFiles = false;
        poolA.AnalyseLoudness = false; // A sits out entirely
        var poolB = vm.Pools.Single(p => p.PoolId == _poolB.Id);
        poolB.ScanFiles = false;
        poolB.AnalyseLoudness = true; // B is analysis-only

        StartScan(vm);

        Assert.Equal(_poolB.Id, vm.SelectedPool!.PoolId);
    }

    [Fact]
    public void PoolStarted_SelectsThatTab_SoTheViewFollowsTheScan()
    {
        var vm = CreateViewModel();
        StartScan(vm);
        // Start selects the first pool; the walk then enters pool B.
        Assert.Equal(_poolA.Id, vm.SelectedPool!.PoolId);

        _bus.Publish(new MediaScanPoolStartedEvent(_poolB.Id));

        Assert.Equal(_poolB.Id, vm.SelectedPool!.PoolId);
    }

    [Fact]
    public void Reactivating_DuringAScan_JumpsToTheActivelyScanningPool()
    {
        // Switching away from the Scan tab and back mid-scan should land on the pool being scanned, even when
        // the user had navigated to a different pool's tab to browse its results in the meantime.
        var vm = CreateViewModel();
        vm.Activator.Activate();
        StartScan(vm); // pool A becomes the actively-scanning pool and is selected
        Assert.Equal(_poolA.Id, vm.SelectedPool!.PoolId);

        // The user clicks over to pool B to look at it while pool A keeps scanning.
        vm.SelectedPool = vm.Pools.Single(p => p.PoolId == _poolB.Id);

        // Leave the tab and come back: the selection jumps back to the pool still being scanned.
        vm.Activator.Deactivate();
        vm.Activator.Activate();

        Assert.Equal(_poolA.Id, vm.SelectedPool!.PoolId);
    }

    [Fact]
    public void ScanCompleted_SettlesEveryBreathingTab()
    {
        var vm = CreateViewModel();
        StartScan(vm);
        _bus.Publish(new MediaScanPoolStartedEvent(_poolB.Id));

        _bus.Publish(new MediaScanCompletedEvent([]));

        Assert.All(vm.Pools, tab => Assert.False(tab.IsActivelyScanning));
    }

    [Fact]
    public void CancellingTheScan_SettlesEveryBreathingTab()
    {
        // A cancelled (or faulted) scan may never publish MediaScanCompletedEvent, so the terminal
        // workflow status is the guaranteed stop for the pulse — no tab may be left breathing.
        var vm = CreateViewModel();
        StartScan(vm);
        _bus.Publish(new MediaScanPoolStartedEvent(_poolB.Id));
        Assert.True(vm.Pools.Single(p => p.PoolId == _poolB.Id).IsActivelyScanning);

        _bus.Publish(new WorkflowStatusChangedEvent(Status(_scanId, WorkflowStatus.Cancelled)));

        Assert.All(vm.Pools, tab => Assert.False(tab.IsActivelyScanning));
    }

    private static WorkflowStatusSnapshot Status(WorkflowId id, WorkflowStatus status) =>
        new(id, "Scan library", "Scan", [ScanPoolNodeParameters.NodeName], 0, 0, 0, 0, null, status);

    // A minimal node-parameter payload for a contributed follow-on node in the append test.
    private sealed record FakeParameters : IWorkflowNodeParameters;

    private static class TestData
    {
        // A consumer the hub only reads metadata from (id → label/plugin-name drive routing + ordering);
        // its session begins as a no-op.
        public static IMediaScanConsumer Consumer(MediaLibraryId id, string label, string? pluginName = null)
        {
            var consumer = Substitute.For<IMediaScanConsumer>();
            consumer.Id.Returns(id);
            consumer.Label.Returns(label);
            consumer.PluginName.Returns(pluginName ?? label);
            consumer.Icon.Returns(PackIconPhosphorIconsKind.File);
            consumer.Mode.Returns(ScanMode.ByDirectory);
            consumer.FileExtensions.Returns(new HashSet<string>());
            consumer.BeginScanAsync(Arg.Any<IReadOnlyCollection<MediaPoolId>>(), Arg.Any<CancellationToken>())
                .Returns(NoOpMediaScanSession.Instance);
            return consumer;
        }
    }
}