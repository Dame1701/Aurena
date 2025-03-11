// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Audora.Core.Repositories;
using Audora.Core.TypedIds;
using Microsoft.EntityFrameworkCore;

namespace Audora.Infrastructure;

internal class PlaylistRepository : IPlaylistRepository
{
    private readonly DbContext _context;
    private readonly DbSet<Playlist> _dbSet;

    public PlaylistRepository(DbContext context)
    {
        _context = context;
        _context.Database.EnsureCreated();
        _dbSet = context.Set<Playlist>();
    }
    
    public async Task AddOrUpdateAsync(Playlist playlist)
    {
        var existingAPlaylist = await _dbSet
            .Include(a => a.Tracks)
            .FirstOrDefaultAsync(a => a.Id == playlist.Id);

        if (existingAPlaylist == null)
        {
            foreach (var track in playlist.Tracks.ToList())
            {
                var existingTrack = await _context.Set<Track>().FindAsync(track.Id);
                if (existingTrack != null)
                {
                    playlist.Tracks.Remove(track);
                    playlist.Tracks.Add(existingTrack);
                }
            }

            await _dbSet.AddAsync(playlist);
        }
        else
        {
            _context.Entry(existingAPlaylist).CurrentValues.SetValues(playlist);

            var existingTrackIds = existingAPlaylist.Tracks.Select(t => t.Id).ToHashSet();

            foreach (var track in playlist.Tracks)
            {
                if (existingTrackIds.Contains(track.Id))
                {
                    var existingTrack = existingAPlaylist.Tracks.First(t => t.Id == track.Id);
                    _context.Entry(existingTrack).CurrentValues.SetValues(track);
                }
                else
                {
                    var dbTrack = await _context.Set<Track>().FindAsync(track.Id);
                    if (dbTrack != null)
                    {
                        existingAPlaylist.Tracks.Add(dbTrack);
                    }
                }
            }
        }

        await _context.SaveChangesAsync();
    }
    
    public async Task<Playlist?> GetPlaylistByIdAsync(PlaylistId id)
    {
        return await _dbSet.Include(a => a.Tracks).FirstOrDefaultAsync(a => a.Id == id);
    }

    public async Task<List<Playlist>> GetAllPlaylistsAsync()
    {
        return await _dbSet.Include(a => a.Tracks).ToListAsync();
    }

    public async IAsyncEnumerable<Playlist> GetAllPlaylistsAsyncEnumerable()
    {
        await foreach (var entity in _dbSet
                           .Include(a => a.Tracks)
                           .OrderBy(e => e.Name)
                           .AsAsyncEnumerable())
        {
            yield return entity;
        }
    }

    public async Task<Playlist?> FindPlaylistByNameAsync(string name)
    {
        return await _dbSet
            .Include(a => a.Tracks)
            .SingleOrDefaultAsync(a => a.Name == name);
    }

    public async Task DeletePlaylistAsync(PlaylistId id)
    {
        var playlist = await _dbSet.FindAsync(id);
        if (playlist == null)
        {
            return;
        }

        _dbSet.Remove(playlist);
        await _context.SaveChangesAsync();
    }
}