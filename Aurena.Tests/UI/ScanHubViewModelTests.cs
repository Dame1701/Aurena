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

    private ScanHubViewModel CreateViewModel(
        string? tabOrder = null, params IPostScanContributor[] contributors)
    {
        _mediaPool.GetAllAsync().Returns([_poolA, _poolB]);
        _engine.SubmitAsync(Arg.Any<WorkflowDefinition>(), Arg.Any<CancellationToken>()).Returns(_scanId);
        _engine.GetActiveAsync(Arg.Any<CancellationToken>()).Returns([]);
        var consumers = new[]
        {
            TestData.Consumer(MediaLibraryIds.AlbumMediaLibraryId, "Albums"),
            TestData.Consumer(MediaLibraryIds.RetroMediaLibraryId, "Retro")
        };
        return new ScanHubViewModel(
            _engine, contributors, consumers, _mediaPool, _bus, Config(tabOrder), new ImmediateDispatcher());
    }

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
            _mediaPool, _bus, Config(null), new ImmediateDispatcher());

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
        contributor.BuildPostScanNodes().Returns(
            ImmutableArray.Create(new WorkflowNodeDefinition("artwork-scan", new FakeParameters())));
        var vm = CreateViewModel(contributors: contributor);

        StartScan(vm);

        _engine.Received(1).SubmitAsync(
            Arg.Is<WorkflowDefinition>(d =>
                d.Nodes.Length == 2 &&
                d.Nodes[0].LogicalName == ScanPoolNodeParameters.NodeName &&
                d.Nodes[1].LogicalName == "artwork-scan"),
            Arg.Any<CancellationToken>());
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