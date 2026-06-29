using System.Collections;
using System.Reactive;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Hosts.Scan;
using Aurena.UI;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.Configuration;
using NSubstitute;
using ReactiveUI;

namespace Aurena.Tests.UI;

// The Scan hub renders one tab per media pool and reacts to the coordinator's scan events, marshalled
// onto the UI thread via IDispatcher (ImmediateDispatcher runs them inline). These tests drive it
// through a synchronous bus and assert the observable routing: found items land in the right pool tab
// tagged by source + status, progress aggregates, and the finalising region tracks post-scan work.
public sealed class ScanHubViewModelTests
{
    private readonly SyncBus _bus = new();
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

    private ScanHubViewModel CreateViewModel(string? tabOrder = null)
    {
        _mediaPool.GetAllAsync().Returns([_poolA, _poolB]);
        var consumers = new[]
        {
            TestData.Consumer(MediaLibraryIds.AlbumMediaLibraryId, "Albums"),
            TestData.Consumer(MediaLibraryIds.RetroMediaLibraryId, "Retro")
        };
        return new ScanHubViewModel(
            new MediaScanCoordinator([], _mediaPool, _bus),
            consumers, _mediaPool, _bus, Config(tabOrder), new ImmediateDispatcher());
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
    public void PostProcess_DrivesFinalisingRegion_AndClearsOnComplete()
    {
        var vm = CreateViewModel();

        _bus.Publish(new MediaScanPostProcessProgressEvent("Downloading artwork", 3, 10, false));
        Assert.True(vm.IsFinalising);
        Assert.Equal("Downloading artwork", vm.FinaliseLabel);
        Assert.Equal(3, vm.FinaliseCurrent);
        Assert.Equal(10, vm.FinaliseTotal);

        _bus.Publish(new MediaScanPostProcessProgressEvent("Artwork up to date", 0, 0, true));
        Assert.False(vm.IsFinalising);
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
            new MediaScanCoordinator([], _mediaPool, _bus),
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

    // ── Scan / finalise / cancel state invariants ───────────────────────────────────────────────
    // These pin the transitions so a future change can't reintroduce a stuck or un-cancellable state —
    // the bug class behind the StartScanAsync try/finally, the shared cancel, and the IsBusy plumbing.

    [Fact]
    public void WhileFinalising_StartIsDisabled_ButCancelStaysAvailable()
    {
        var vm = CreateViewModel();

        _bus.Publish(new MediaScanPostProcessProgressEvent("Downloading artwork", 1, 10, false));

        Assert.True(vm.IsBusy);
        Assert.False(CanExecuteNow(vm.StartScanCommand));
        Assert.True(CanExecuteNow(vm.CancelScanCommand));
    }

    [Fact]
    public void Cancel_WhileFinalising_RequestsPostProcessCancellation_AndLatchesCancelling()
    {
        var vm = CreateViewModel();
        _bus.Publish(new MediaScanPostProcessProgressEvent("Downloading artwork", 1, 10, false));

        vm.CancelScanCommand.Execute().Subscribe();

        // The shared cancel reaches the finalising phase's owner via the command, and latches so the
        // button can't be hammered while the cancel is in flight.
        Assert.True(vm.IsCancelling);
        Assert.Contains(_bus.Published, e => e is CancelMediaScanPostProcessRequestedEvent);
        Assert.False(CanExecuteNow(vm.CancelScanCommand));
    }

    [Fact]
    public void FinaliseComplete_ClearsCancelling_AndReenablesStart()
    {
        var vm = CreateViewModel();
        // Finalising only follows a scan, so a pool is loaded and selected — and Start re-enables only
        // when one is. Load the tabs first so the precondition matches the real flow.
        StartScan(vm);
        _bus.Publish(new MediaScanPostProcessProgressEvent("Downloading artwork", 1, 10, false));
        vm.CancelScanCommand.Execute().Subscribe();

        _bus.Publish(new MediaScanPostProcessProgressEvent("Artwork up to date", 0, 0, true));

        Assert.False(vm.IsFinalising);
        Assert.False(vm.IsCancelling);
        Assert.False(vm.IsBusy);
        Assert.True(CanExecuteNow(vm.StartScanCommand));
    }

    [Fact]
    public void Scan_ThatThrows_ResetsScanningState_RatherThanStickingBusy()
    {
        // A coordinator whose ScanAsync faults (its consumer enumeration throws) must still leave the
        // hub recoverable — not stuck "scanning" with a disabled start and a dead cancel.
        _mediaPool.GetAllAsync().Returns([_poolA]);
        var vm = new ScanHubViewModel(
            new MediaScanCoordinator(new ThrowingConsumers(), _mediaPool, _bus),
            [TestData.Consumer(MediaLibraryIds.AlbumMediaLibraryId, "Albums")],
            _mediaPool, _bus, Config(null), new ImmediateDispatcher());

        using var thrown = vm.StartScanCommand.ThrownExceptions.Subscribe(_ => { });
        vm.StartScanCommand.Execute().Subscribe(_ => { }, _ => { });

        Assert.False(vm.IsScanning);
        Assert.False(vm.IsBusy);
        Assert.True(CanExecuteNow(vm.StartScanCommand));
    }

    // Reads a command's current CanExecute synchronously — it replays the latest value on subscribe.
    private static bool CanExecuteNow(ReactiveCommand<Unit, Unit> command)
    {
        var canExecute = false;
        using var subscription = command.CanExecute.Subscribe(value => canExecute = value);
        return canExecute;
    }

    // A consumer sequence that throws when enumerated, so the coordinator's ScanAsync faults on its
    // first line (consumers.ToList()) — used to exercise the hub's exception-safe scan-state reset.
    private sealed class ThrowingConsumers : IEnumerable<IMediaScanConsumer>
    {
        public IEnumerator<IMediaScanConsumer> GetEnumerator() => throw new InvalidOperationException("scan boom");
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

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