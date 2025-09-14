// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Repositories;
using Audora.Core.TypedIds;
using Microsoft.EntityFrameworkCore;

namespace Album.Plugin.Repository;

internal class AlbumRepository : IAlbumRepository
{
    private readonly AlbumContext _context;
    private readonly DbSet<Audora.Core.Models.Album> _dbSet;

    public AlbumRepository(AlbumContext context)
    {
        _context = context;
        _context.Database.EnsureCreated();
        _dbSet = context.Set<Audora.Core.Models.Album>();
    }

    public async Task AddOrUpdateAsync(Audora.Core.Models.Album album)
    {
        var existingAlbum = await _dbSet
            .Include(a => a.Tracks)
            .FirstOrDefaultAsync(a => a.Id == album.Id);

        if (existingAlbum == null)
        {
            await _dbSet.AddAsync(album);
        }
        else
        {
            _context.Entry(existingAlbum).CurrentValues.SetValues(album);

            foreach (var track in album.Tracks)
            {
                var existingTrack = existingAlbum.Tracks.First(t => t.Id == track.Id);
                _context.Entry(existingTrack).CurrentValues.SetValues(track);
            }

            var tracksToRemove = existingAlbum.Tracks
                .Where(t => album.Tracks.All(nt => nt.Id != t.Id))
                .ToList();

            foreach (var track in tracksToRemove)
            {
                _context.Remove(track);
            }
        }

        await _context.SaveChangesAsync();
    }

    public async Task<Audora.Core.Models.Album?> GetAlbumByIdAsync(AlbumId id)
    {
        return await _dbSet.Include(a => a.Tracks).FirstOrDefaultAsync(a => a.Id == id);
    }

    public async Task<List<Audora.Core.Models.Album>> GetAllAlbumsAsync()
    {
        return await _dbSet.Include(a => a.Tracks).ToListAsync();
    }

    public async IAsyncEnumerable<Audora.Core.Models.Album> GetAllAlbumsAsyncEnumerable()
    {
        await foreach (var entity in _dbSet
                           .Include(a => a.Tracks)
                           .OrderBy(e => e.Name)
                           .AsNoTracking()
                           .AsAsyncEnumerable())
        {
            yield return entity;
        }
    }

    public async Task<Audora.Core.Models.Album?> FindAlbumByNameAsync(string name)
    {
        return await _dbSet
            .Include(a => a.Tracks)
            .SingleOrDefaultAsync(a => a.Name == name);
    }

    public async Task DeleteAlbumAsync(AlbumId id)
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