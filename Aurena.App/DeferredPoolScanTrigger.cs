// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.UI;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aurena;

/// <summary>
///     Fires the scan that was deferred while a pool was offline. When the mounter brings a network pool back
///     online it publishes <see cref="MediaPoolReachabilityChangedEvent" />; this runs a scan scoped to just
///     that pool so the library picks up whatever changed while it was away.
/// </summary>
internal sealed class DeferredPoolScanTrigger(
    IMediaScanCoordinator coordinator,
    IMemoryMessageBus messageBus,
    ILogger<DeferredPoolScanTrigger> logger) : IHostedService
{
    private IDisposable? _subscription;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _subscription = messageBus.SubscribeAsync<MediaPoolReachabilityChangedEvent>(OnReachabilityChangedAsync);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _subscription?.Dispose();
        return Task.CompletedTask;
    }

    private async Task OnReachabilityChangedAsync(MediaPoolReachabilityChangedEvent reachabilityChanged)
    {
        if (reachabilityChanged.Reachability != PoolReachability.Online)
        {
            return;
        }

        // Awaited on the bus's serial queue (not fire-and-forget), so it doesn't escape the serialization
        // guard; the coordinator's own atomic start gate means a scan already in flight simply absorbs this.
        try
        {
            await coordinator.ScanAsync([reachabilityChanged.PoolId]);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Deferred scan of pool {Pool} failed", reachabilityChanged.PoolId);
        }
    }
}