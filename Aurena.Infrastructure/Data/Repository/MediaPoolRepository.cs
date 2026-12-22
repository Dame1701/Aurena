// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Microsoft.EntityFrameworkCore;

namespace Aurena.Infrastructure.Data.Repository;

// Internal to Infrastructure — all access to media pools goes through IMediaPoolService.
// Write methods stage; the caller commits via IUnitOfWork<AurenaContext>.
internal interface IMediaPoolRepository
{
    Task<List<MediaPool>> GetAllAsync();
    Task<MediaPool?> GetByIdAsync(MediaPoolId id);
    void Add(MediaPool pool);
    Task UpdateAsync(MediaPool pool);
    Task DeleteAsync(MediaPoolId id);
    Task SetDefaultAsync(MediaPoolId id);

    // Stamps the given pools' last-scanned time in one pass, touching only that column. Staged; the caller commits.
    Task SetLastScannedAsync(IReadOnlyCollection<MediaPoolId> ids, DateTime whenUtc);
}

internal class MediaPoolRepository(AurenaContext context) : IMediaPoolRepository
{
    private readonly DbSet<MediaPool> _dbSet = context.Set<MediaPool>();

    public async Task<List<MediaPool>> GetAllAsync()
        => await _dbSet.ToListAsync();

    public async Task<MediaPool?> GetByIdAsync(MediaPoolId id)
        => await _dbSet.FindAsync(id);

    public void Add(MediaPool pool)
    {
        _dbSet.Add(pool);
    }

    public async Task UpdateAsync(MediaPool pool)
    {
        var existing = await _dbSet.FindAsync(pool.Id);
        if (existing is null)
        {
            return;
        }

        context.Entry(existing).CurrentValues.SetValues(pool);
    }

    public async Task DeleteAsync(MediaPoolId id)
    {
        var pool = await _dbSet.FindAsync(id);
        if (pool is null)
        {
            return;
        }

        _dbSet.Remove(pool);
    }

    public async Task SetDefaultAsync(MediaPoolId id)
    {
        var all = await _dbSet.ToListAsync();
        foreach (var pool in all)
        {
            pool.IsDefault = pool.Id == id;
        }
    }

    public async Task SetLastScannedAsync(IReadOnlyCollection<MediaPoolId> ids, DateTime whenUtc)
    {
        // Load and mutate the tracked entity so only LastScannedUtc changes — no whole-row SetValues that could
        // clobber a field the caller didn't carry. A vanished pool (deleted mid-scan) is simply skipped.
        foreach (var id in ids)
        {
            if (await _dbSet.FindAsync(id) is { } pool)
            {
                pool.LastScannedUtc = whenUtc;
            }
        }
    }
}