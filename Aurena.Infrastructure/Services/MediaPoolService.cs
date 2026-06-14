// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.Infrastructure.Repository;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Infrastructure.Services;

// Singleton cache + write-through over the (internal) IMediaPoolRepository. Reads are
// lock-free against an immutable snapshot; the snapshot is swapped wholesale on mutation.
// First read primes the cache once (call GetAllAsync at startup to avoid the blocking path).
internal sealed class MediaPoolService(IServiceScopeFactory scopeFactory, IMemoryMessageBus messageBus)
    : IMediaPoolService
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile Dictionary<MediaPoolId, MediaPool>? _cache;

    public async Task<IReadOnlyList<MediaPool>> GetAllAsync()
    {
        await EnsureLoadedAsync().ConfigureAwait(false);
        return _cache!.Values.InDisplayOrder().ToList();
    }

    public MediaPool? GetById(MediaPoolId id)
    {
        return EnsureLoaded().GetValueOrDefault(id);
    }

    public string ResolvePath(ITrack track)
    {
        return track is IFileTrack fileTrack ? Resolve(fileTrack.MediaPoolId, track.FilePath) : track.FilePath;
    }

    public string Resolve(MediaPoolId mediaPoolId, string relativePath)
    {
        return GetById(mediaPoolId) is { } pool ? pool.ToAbsolute(relativePath) : relativePath;
    }

    public string ToRelative(MediaPoolId mediaPoolId, string absolutePath)
    {
        return GetById(mediaPoolId) is { } pool ? pool.ToRelative(absolutePath) : absolutePath;
    }

    public async Task<MediaPool> AddAsync(string name, string rootPath, bool isDefault)
    {
        var pool = new MediaPool
            { Id = MediaPoolId.Generate(), Name = name, RootPath = rootPath, IsDefault = isDefault };
        await WithRepositoryAsync(async repo =>
        {
            if (isDefault)
            {
                await repo.SetDefaultAsync(MediaPoolId.Empty).ConfigureAwait(false);
            }

            repo.Add(pool);
        }).ConfigureAwait(false);
        await ReloadAsync().ConfigureAwait(false);
        return pool;
    }

    public async Task UpdateAsync(MediaPool pool)
    {
        await WithRepositoryAsync(async repo =>
        {
            if (pool.IsDefault)
            {
                await repo.SetDefaultAsync(pool.Id).ConfigureAwait(false);
            }

            await repo.UpdateAsync(pool).ConfigureAwait(false);
        }).ConfigureAwait(false);
        await ReloadAsync().ConfigureAwait(false);
    }

    public async Task DeleteAsync(MediaPoolId id)
    {
        await WithRepositoryAsync(repo => repo.DeleteAsync(id)).ConfigureAwait(false);
        await ReloadAsync().ConfigureAwait(false);
    }

    public async Task SetDefaultAsync(MediaPoolId id)
    {
        await WithRepositoryAsync(repo => repo.SetDefaultAsync(id)).ConfigureAwait(false);
        await ReloadAsync().ConfigureAwait(false);
    }

    private Dictionary<MediaPoolId, MediaPool> EnsureLoaded()
    {
        if (_cache is not null)
        {
            return _cache;
        }

        _gate.Wait();
        try
        {
            return _cache ??= LoadAsync().GetAwaiter().GetResult();
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task EnsureLoadedAsync()
    {
        if (_cache is not null)
        {
            return;
        }

        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _cache ??= await LoadAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    // Only ever called after a mutation, so this is the single place to announce the change.
    private async Task ReloadAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _cache = await LoadAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }

        messageBus.Publish(new MediaPoolsChangedEvent());
    }

    private async Task<Dictionary<MediaPoolId, MediaPool>> LoadAsync()
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IMediaPoolRepository>();
        var pools = await repo.GetAllAsync().ConfigureAwait(false);
        return pools.ToDictionary(p => p.Id);
    }

    private async Task WithRepositoryAsync(Func<IMediaPoolRepository, Task> action)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IMediaPoolRepository>();
        await action(repo).ConfigureAwait(false);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<AurenaContext>>()
            .SaveChangesAsync().ConfigureAwait(false);
    }
}