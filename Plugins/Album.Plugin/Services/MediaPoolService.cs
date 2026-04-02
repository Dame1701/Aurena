// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.Models;
using Audora.Infrastructure.Repository;
using Audora.UI;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin.Services;

internal class MediaPoolService : IMediaPoolService
{
    private readonly IServiceScopeFactory _serviceScopeFactory;

    public MediaPoolService(IServiceScopeFactory serviceScopeFactory)
    {
        _serviceScopeFactory = serviceScopeFactory;
    }

    public async Task<List<MediaPoolItem>> GetAllAsync()
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IMediaPoolRepository>();
        var pools = await repo.GetAllAsync();
        return pools.Select(ToItem).ToList();
    }

    public async Task<MediaPoolItem> AddAsync(string name, string rootPath, bool isDefault)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IMediaPoolRepository>();

        if (isDefault)
        {
            await repo.SetDefaultAsync(Guid.Empty); // clears all defaults
        }

        var pool = new MediaPool
        {
            Id = Guid.NewGuid(),
            Name = name,
            RootPath = rootPath,
            IsDefault = isDefault
        };

        await repo.AddAsync(pool);
        return ToItem(pool);
    }

    public async Task UpdateAsync(MediaPoolItem item)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IMediaPoolRepository>();

        if (item.IsDefault)
        {
            await repo.SetDefaultAsync(item.Id);
        }

        var pool = new MediaPool
        {
            Id = item.Id,
            Name = item.Name,
            RootPath = item.RootPath,
            IsDefault = item.IsDefault
        };

        await repo.UpdateAsync(pool);
    }

    public async Task DeleteAsync(Guid id)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IMediaPoolRepository>();
        await repo.DeleteAsync(id);
    }

    public async Task SetDefaultAsync(Guid id)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IMediaPoolRepository>();
        await repo.SetDefaultAsync(id);
    }

    private static MediaPoolItem ToItem(MediaPool pool)
    {
        return new MediaPoolItem
        {
            Id = pool.Id,
            Name = pool.Name,
            RootPath = pool.RootPath,
            IsDefault = pool.IsDefault
        };
    }
}