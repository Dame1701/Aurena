// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure.Data.Services;

/// <summary>
///     Keeps network media pools mounted. At startup it mounts every network pool; thereafter it reconciles
///     whenever the pool set changes (a pool added, edited or removed in the editor), mounting new ones,
///     unmounting removed ones, and remounting one whose connection descriptor changed. On a successful mount
///     it records the pool's live location (via <see cref="IMediaPoolService.SetRuntimeRootPathAsync" />) so
///     scanning and playback resolve against the current mount point, and publishes
///     <see cref="MediaPoolReachabilityChangedEvent" />; a failure leaves the pool offline (preserved, scan
///     deferred). All mount/unmount work runs on the bus's serial queue (or at startup), so
///     <see cref="_mounted" /> is only ever touched from one lane.
/// </summary>
internal sealed class MediaPoolMountCoordinator(
    IMediaPoolService mediaPoolService,
    IShareMounter shareMounter,
    IMemoryMessageBus messageBus,
    ILogger<MediaPoolMountCoordinator> logger) : IHostedService
{
    // What this coordinator currently has mounted, keyed by pool id: the mount point (to unmount) and the
    // descriptor it was mounted with (to detect an edit that needs a remount).
    private readonly Dictionary<MediaPoolId, MountedShare> _mounted = [];
    private IDisposable? _subscription;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        // Subscribe before the first reconcile so a change arriving mid-startup isn't missed; the bus
        // serializes handlers, so the two reconciles can't interleave.
        _subscription = messageBus.SubscribeAsync<MediaPoolsChangedEvent>(_ => ReconcileAsync(CancellationToken.None));
        await ReconcileAsync(cancellationToken);
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _subscription?.Dispose();
        foreach (var (_, mounted) in _mounted)
        {
            await UnmountAsync(mounted.MountPoint, cancellationToken);
        }

        _mounted.Clear();
    }

    private async Task ReconcileAsync(CancellationToken cancellationToken)
    {
        var network = (await mediaPoolService.GetAllAsync())
            .Where(p => p.Kind != PoolKind.LocalFolder)
            .ToDictionary(p => p.Id);

        // Unmount anything that's gone, turned local, or had its descriptor edited (an edited pool is then
        // re-mounted by the loop below).
        foreach (var (id, mounted) in _mounted.ToList())
        {
            if (!network.TryGetValue(id, out var pool) || DescriptorFor(pool) != mounted.Descriptor)
            {
                await UnmountAsync(mounted.MountPoint, cancellationToken);
                _mounted.Remove(id);
                await mediaPoolService.SetRuntimeRootPathAsync(id, null);
            }
        }

        // Mount every network pool not currently mounted.
        foreach (var pool in network.Values)
        {
            if (!_mounted.ContainsKey(pool.Id))
            {
                await MountAsync(pool, cancellationToken);
            }
        }
    }

    private async Task MountAsync(MediaPool pool, CancellationToken cancellationToken)
    {
        var descriptor = DescriptorFor(pool);
        if (descriptor is null)
        {
            logger.LogWarning("Network pool {Pool} has no host/share configured; leaving it offline", pool.Name);
            Publish(pool.Id, PoolReachability.Offline);
            return;
        }

        MountResult result;
        try
        {
            result = await shareMounter.MountAsync(descriptor, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Mounting network pool {Pool} threw", pool.Name);
            Publish(pool.Id, PoolReachability.Offline);
            return;
        }

        if (result is { Success: true, MountPoint: { } mountPoint })
        {
            _mounted[pool.Id] = new MountedShare(mountPoint, descriptor);
            await mediaPoolService.SetRuntimeRootPathAsync(pool.Id, mountPoint);
            Publish(pool.Id, PoolReachability.Online);
        }
        else
        {
            logger.LogWarning("Could not mount network pool {Pool}: {Error}", pool.Name, result.Error);
            Publish(pool.Id, PoolReachability.Offline);
        }
    }

    private async Task UnmountAsync(string mountPoint, CancellationToken cancellationToken)
    {
        try
        {
            await shareMounter.UnmountAsync(mountPoint, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Unmounting share at {MountPoint} failed", mountPoint);
        }
    }

    // The mount descriptor for a pool, or null when it lacks the host/share a mount needs.
    private static PoolMountDescriptor? DescriptorFor(MediaPool pool)
        => string.IsNullOrWhiteSpace(pool.Host) || string.IsNullOrWhiteSpace(pool.ShareOrExport)
            ? null
            : new PoolMountDescriptor(pool.Id, pool.Kind, pool.Host, pool.ShareOrExport, pool.Username);

    private void Publish(MediaPoolId poolId, PoolReachability reachability)
        => messageBus.Publish(new MediaPoolReachabilityChangedEvent(poolId, reachability));

    private readonly record struct MountedShare(string MountPoint, PoolMountDescriptor Descriptor);
}