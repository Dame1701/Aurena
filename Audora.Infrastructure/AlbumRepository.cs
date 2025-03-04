// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Audora.Core.Repositories;
using Audora.Core.TypedIds;
using Microsoft.EntityFrameworkCore;

namespace Audora.Infrastructure;

internal class AlbumRepository : IAlbumRepository
{
    private readonly DbContext _context;
    private readonly DbSet<Album> _dbSet;
    
    public AlbumRepository(DbContext context)
    {
        _context = context;
        _context.Database.EnsureCreated();
        _dbSet = context.Set<Album>();
    }

    public async Task AddOrUpdateAlbumAsync(Album album)
    {
        var entry = _dbSet.Entry(album);
        if (entry.State == EntityState.Detached)
        {
            await _dbSet.AddAsync(album);
        }
        await _context.SaveChangesAsync();
    }

    public async Task<Album?> GetAlbumByIdAsync(AlbumId id)
    {
        return await _dbSet.Include(a => a.Tracks).FirstOrDefaultAsync(a => a.Id == id);
    }

    public async Task<List<Album>> GetAllAlbumsAsync()
    {
        return await _dbSet.Include(a => a.Tracks).ToListAsync();
    }
    
    public async IAsyncEnumerable<Album> GetAllAlbumsAsyncEnumerable()
    {
        await foreach (var entity in _dbSet
                           .Include(a => a.Tracks)
                           .OrderBy(e => e.Name)
                           .AsAsyncEnumerable())
        {
            yield return entity;
        }
    }

    public async Task<Album?> FindAlbumByNameAsync(string name)
    {
        return await _dbSet
            .Include(a => a.Tracks)
            .SingleOrDefaultAsync(a => a.Name == name);
    }
    
    public async Task DeleteAlbumAsync(Guid id)
    {
        var album = await _dbSet.FindAsync(id);
        if (album == null)
        {
            return;
        }
        _dbSet.Remove(album);
        await _context.SaveChangesAsync();
    }
}
