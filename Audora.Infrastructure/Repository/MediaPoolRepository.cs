// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace Audora.Infrastructure.Repository;

// Internal to Infrastructure — all access to media pools goes through IMediaPoolService.
internal interface IMediaPoolRepository
{
    Task<List<MediaPool>> GetAllAsync();
    Task<MediaPool?> GetByIdAsync(Guid id);
    Task AddAsync(MediaPool pool);
    Task UpdateAsync(MediaPool pool);
    Task DeleteAsync(Guid id);
    Task SetDefaultAsync(Guid id);
}

internal class MediaPoolRepository(AudoraContext context) : IMediaPoolRepository
{
    private readonly DbSet<MediaPool> _dbSet = context.Set<MediaPool>();

    public async Task<List<MediaPool>> GetAllAsync()
    {
        return await _dbSet.ToListAsync();
    }

    public async Task<MediaPool?> GetByIdAsync(Guid id)
    {
        return await _dbSet.FindAsync(id);
    }

    public async Task AddAsync(MediaPool pool)
    {
        await _dbSet.AddAsync(pool);
        await context.SaveChangesAsync();
    }

    public async Task UpdateAsync(MediaPool pool)
    {
        var existing = await _dbSet.FindAsync(pool.Id);
        if (existing is null)
        {
            return;
        }

        context.Entry(existing).CurrentValues.SetValues(pool);
        await context.SaveChangesAsync();
    }

    public async Task DeleteAsync(Guid id)
    {
        var pool = await _dbSet.FindAsync(id);
        if (pool is null)
        {
            return;
        }

        _dbSet.Remove(pool);
        await context.SaveChangesAsync();
    }

    public async Task SetDefaultAsync(Guid id)
    {
        var all = await _dbSet.ToListAsync();
        foreach (var pool in all)
        {
            pool.IsDefault = pool.Id == id;
        }

        await context.SaveChangesAsync();
    }
}