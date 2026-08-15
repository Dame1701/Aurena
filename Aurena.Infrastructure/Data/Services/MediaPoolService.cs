// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.Concurrent;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data.Repository;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure.Data.Services;

// Singleton cache + write-through over the (internal) IMediaPoolRepository. Reads are lock-free against
// an immutable snapshot; the snapshot is replaced wholesale on mutation (the WriteGatedCache reloads it).
// First read primes the cache once (call GetAllAsync at startup to avoid the blocking path).
internal sealed class MediaPoolService : IMediaPoolService
{
    // Runtime mount points for network pools, keyed by pool id — the current location the mounter attached a
    // share at. Overlaid onto RootPath as pools load so a remount (to a different point) needs no data change
    // and never survives as stale persisted state. Declared before _cache so the load delegate can read it.
    private readonly ConcurrentDictionary<MediaPoolId, string> _runtimeRootPaths = new();

    private readonly WriteGatedCache<Dictionary<MediaPoolId, MediaPool>> _cache;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IMemoryMessageBus _messageBus;

    public MediaPoolService(
        IServiceScopeFactory scopeFactory,
        IMemoryMessageBus messageBus,
        ILogger<MediaPoolService> logger)
    {
        _scopeFactory = scopeFactory;
        _messageBus = messageBus;
        _cache = new WriteGatedCache<Dictionary<MediaPoolId, MediaPool>>(scopeFactory, LoadFromDbAsync, logger);
    }

    public async Task<IReadOnlyList<MediaPool>> GetAllAsync()
    {
        var pools = await _cache.GetAsync();
        return pools.Values.InDisplayOrder().ToList();
    }

    public MediaPool? GetById(MediaPoolId id)
        => _cache.Get().GetValueOrDefault(id);

    public string ResolvePath(ITrack track)
        => track is IFileTrack fileTrack ? Resolve(fileTrack.MediaPoolId, track.FilePath) : track.FilePath;

    public string Resolve(MediaPoolId mediaPoolId, string relativePath)
        => GetById(mediaPoolId) is { } pool ? pool.ToAbsolute(relativePath) : relativePath;

    public string ToRelative(MediaPoolId mediaPoolId, string absolutePath)
        => GetById(mediaPoolId) is { } pool ? pool.ToRelative(absolutePath) : absolutePath;

    public Task<MediaPool> AddAsync(string name, string rootPath, bool isDefault)
        => AddAsync(new MediaPool
        {
            Id = MediaPoolId.Generate(),
            Name = name,
            RootPath = rootPath,
            IsDefault = isDefault
        });

    public async Task<MediaPool> AddAsync(MediaPool pool)
    {
        await WithRepositoryAsync(async repo =>
        {
            if (pool.IsDefault)
            {
                await repo.SetDefaultAsync(MediaPoolId.Empty);
            }

            repo.Add(pool);
        });
        await ReloadAndAnnounceAsync();
        return pool;
    }

    public async Task UpdateAsync(MediaPool pool)
    {
        await WithRepositoryAsync(async repo =>
        {
            if (pool.IsDefault)
            {
                await repo.SetDefaultAsync(pool.Id);
            }

            await repo.UpdateAsync(pool);
        });
        await ReloadAndAnnounceAsync();
    }

    public async Task DeleteAsync(MediaPoolId id)
    {
        await WithRepositoryAsync(repo => repo.DeleteAsync(id));
        await ReloadAndAnnounceAsync();
    }

    public async Task SetDefaultAsync(MediaPoolId id)
    {
        await WithRepositoryAsync(repo => repo.SetDefaultAsync(id));
        await ReloadAndAnnounceAsync();
    }

    public async Task SetRuntimeRootPathAsync(MediaPoolId id, string? rootPath)
    {
        if (string.IsNullOrEmpty(rootPath))
        {
            _runtimeRootPaths.TryRemove(id, out _);
        }
        else
        {
            _runtimeRootPaths[id] = rootPath;
        }

        // Rebuild the cache so the overlay in LoadFromDbAsync takes effect for the next read. Not a pool-set
        // change (nothing was added/removed/renamed), so this deliberately doesn't announce MediaPoolsChanged;
        // the mounter publishes MediaPoolReachabilityChanged for the location change instead.
        await _cache.ReloadAsync();
    }

    // Only ever called after a mutation, so this is the single place to announce the change.
    private async Task ReloadAndAnnounceAsync()
    {
        await _cache.ReloadAsync();
        _messageBus.Publish(new MediaPoolsChangedEvent());
    }

    private async Task<Dictionary<MediaPoolId, MediaPool>> LoadFromDbAsync(IServiceProvider scope)
    {
        var repo = scope.GetRequiredService<IMediaPoolRepository>();
        var pools = await repo.GetAllAsync();

        // Overlay any live mount point onto the pool's RootPath, so a network pool resolves against wherever
        // it's mounted right now rather than the (empty/stale) persisted value.
        foreach (var pool in pools)
        {
            if (_runtimeRootPaths.TryGetValue(pool.Id, out var runtimeRootPath))
            {
                pool.RootPath = runtimeRootPath;
            }
        }

        return pools.ToDictionary(p => p.Id);
    }

    private async Task WithRepositoryAsync(Func<IMediaPoolRepository, Task> action)
    {
        using var scope = _scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IMediaPoolRepository>();
        await action(repo);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<AurenaContext>>()
            .SaveChangesAsync();
    }
}