// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Aurena.Tests.Infrastructure;

// The mount coordinator brings network pools online at startup: it mounts each via IShareMounter, records the
// live mount point on the pool service, and announces reachability. A failure (or a local pool) leaves things
// untouched. These drive it with a mock mounter — the real macOS mounter is integration-tested opt-in.
public sealed class MediaPoolMountCoordinatorTests
{
    private readonly SyncBus _bus = new();
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly IShareMounter _mounter = Substitute.For<IShareMounter>();

    private MediaPoolMountCoordinator CreateCoordinator()
        => new(_mediaPool, _mounter, _bus, NullLogger<MediaPoolMountCoordinator>.Instance);

    private static MediaPool NetworkPool(PoolKind kind = PoolKind.Smb, string? host = "nas.local", string? share = "music")
        => new()
        {
            Id = MediaPoolId.Generate(),
            Name = "NAS",
            Kind = kind,
            Host = host,
            ShareOrExport = share,
            Username = "damien"
        };

    private MediaPoolReachabilityChangedEvent? ReachabilityFor(MediaPoolId id)
        => _bus.Published.OfType<MediaPoolReachabilityChangedEvent>().SingleOrDefault(e => e.PoolId == id);

    [Fact]
    public async Task MountedNetworkPool_SetsItsRuntimeMountPoint_AndAnnouncesOnline()
    {
        // Arrange — an SMB pool the mounter attaches at a mount point.
        var pool = NetworkPool();
        _mediaPool.GetAllAsync().Returns([pool]);
        _mounter.MountAsync(Arg.Any<PoolMountDescriptor>(), Arg.Any<CancellationToken>())
            .Returns(MountResult.Mounted("/Volumes/music"));

        // Act
        await CreateCoordinator().StartAsync(CancellationToken.None);

        // Assert — the pool's live location was recorded and it was announced online.
        await _mediaPool.Received(1).SetRuntimeRootPathAsync(pool.Id, "/Volumes/music");
        Assert.Equal(PoolReachability.Online, ReachabilityFor(pool.Id)?.Reachability);
    }

    [Fact]
    public async Task MountFailure_AnnouncesOffline_AndSetsNoMountPoint()
    {
        // Arrange — the share can't be reached right now.
        var pool = NetworkPool();
        _mediaPool.GetAllAsync().Returns([pool]);
        _mounter.MountAsync(Arg.Any<PoolMountDescriptor>(), Arg.Any<CancellationToken>())
            .Returns(MountResult.Failed("host unreachable"));

        // Act
        await CreateCoordinator().StartAsync(CancellationToken.None);

        // Assert — offline, and no runtime location was set (the pool is preserved, not resolved to nowhere).
        await _mediaPool.DidNotReceive().SetRuntimeRootPathAsync(pool.Id, Arg.Any<string?>());
        Assert.Equal(PoolReachability.Offline, ReachabilityFor(pool.Id)?.Reachability);
    }

    [Fact]
    public async Task NetworkPoolMissingItsHost_AnnouncesOffline_WithoutAttemptingAMount()
    {
        var pool = NetworkPool(host: null);
        _mediaPool.GetAllAsync().Returns([pool]);

        await CreateCoordinator().StartAsync(CancellationToken.None);

        await _mounter.DidNotReceive().MountAsync(Arg.Any<PoolMountDescriptor>(), Arg.Any<CancellationToken>());
        Assert.Equal(PoolReachability.Offline, ReachabilityFor(pool.Id)?.Reachability);
    }

    [Fact]
    public async Task LocalPool_IsIgnored()
    {
        var pool = NetworkPool(PoolKind.LocalFolder);
        _mediaPool.GetAllAsync().Returns([pool]);

        await CreateCoordinator().StartAsync(CancellationToken.None);

        await _mounter.DidNotReceive().MountAsync(Arg.Any<PoolMountDescriptor>(), Arg.Any<CancellationToken>());
        Assert.Null(ReachabilityFor(pool.Id));
    }

    [Fact]
    public async Task PoolAddedAtRuntime_IsMounted_WhenThePoolSetChanges()
    {
        // Arrange — start with no network pools, then a new SMB pool appears and the pool-set change fires.
        var coordinator = CreateCoordinator();
        await coordinator.StartAsync(CancellationToken.None);

        var added = NetworkPool();
        _mediaPool.GetAllAsync().Returns([added]);
        _mounter.MountAsync(Arg.Any<PoolMountDescriptor>(), Arg.Any<CancellationToken>())
            .Returns(MountResult.Mounted("/Volumes/music"));

        // Act — the coordinator subscribed at startup; publishing the change drives a reconcile.
        _bus.Publish(new MediaPoolsChangedEvent());

        // Assert — the newly-added pool got mounted and announced online.
        await _mediaPool.Received(1).SetRuntimeRootPathAsync(added.Id, "/Volumes/music");
        Assert.Equal(PoolReachability.Online, ReachabilityFor(added.Id)?.Reachability);
    }

    [Fact]
    public async Task StopAsync_UnmountsEveryShareItMounted()
    {
        var pool = NetworkPool();
        _mediaPool.GetAllAsync().Returns([pool]);
        _mounter.MountAsync(Arg.Any<PoolMountDescriptor>(), Arg.Any<CancellationToken>())
            .Returns(MountResult.Mounted("/Volumes/music"));

        var coordinator = CreateCoordinator();
        await coordinator.StartAsync(CancellationToken.None);
        await coordinator.StopAsync(CancellationToken.None);

        await _mounter.Received(1).UnmountAsync("/Volumes/music", Arg.Any<CancellationToken>());
    }
}