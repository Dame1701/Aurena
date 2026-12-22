// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Aurena.Tests.UI;

// When the mounter brings a pool back online it publishes a reachability event; the trigger responds by
// scanning just that pool (the scan deferred while it was offline). An offline event does nothing.
public sealed class DeferredPoolScanTriggerTests
{
    private readonly SyncBus _bus = new();
    private readonly IMediaScanCoordinator _coordinator = Substitute.For<IMediaScanCoordinator>();

    private DeferredPoolScanTrigger CreateAndStart()
    {
        var trigger = new DeferredPoolScanTrigger(_coordinator, _bus, NullLogger<DeferredPoolScanTrigger>.Instance);
        trigger.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
        return trigger;
    }

    [Fact]
    public void PoolComingOnline_ScansJustThatPool()
    {
        CreateAndStart();
        var poolId = MediaPoolId.Generate();

        _bus.Publish(new MediaPoolReachabilityChangedEvent(poolId, PoolReachability.Online));

        _coordinator.Received(1).ScanAsync(
            Arg.Is<IReadOnlyCollection<MediaPoolId>>(ids => ids.Single() == poolId),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void PoolGoingOffline_DoesNotScan()
    {
        CreateAndStart();

        _bus.Publish(new MediaPoolReachabilityChangedEvent(MediaPoolId.Generate(), PoolReachability.Offline));

        _coordinator.DidNotReceive().ScanAsync(
            Arg.Any<IReadOnlyCollection<MediaPoolId>?>(), Arg.Any<CancellationToken>());
    }
}