// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace Audora.Infrastructure.Repository;

public class MediaPoolRepository
{
    private readonly AudoraContext _context;
    private readonly DbSet<MediaPool> _dbSet;

    public MediaPoolRepository(AudoraContext context)
    {
        _context = context;
        _dbSet = context.Set<MediaPool>();
    }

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
        await _context.SaveChangesAsync();
    }

    public async Task UpdateAsync(MediaPool pool)
    {
        var existing = await _dbSet.FindAsync(pool.Id);
        if (existing is null)
        {
            return;
        }

        _context.Entry(existing).CurrentValues.SetValues(pool);
        await _context.SaveChangesAsync();
    }

    public async Task DeleteAsync(Guid id)
    {
        var pool = await _dbSet.FindAsync(id);
        if (pool is null)
        {
            return;
        }

        _dbSet.Remove(pool);
        await _context.SaveChangesAsync();
    }

    public async Task SetDefaultAsync(Guid id)
    {
        var all = await _dbSet.ToListAsync();
        foreach (var pool in all)
        {
            pool.IsDefault = pool.Id == id;
        }

        await _context.SaveChangesAsync();
    }
}