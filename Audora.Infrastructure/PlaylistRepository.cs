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
        var existingPlaylist = await _dbSet
            .Include(a => a.PlaylistTracks)
            .FirstOrDefaultAsync(a => a.Id == playlist.Id);

        if (existingPlaylist == null)
        {
            foreach (var playlistTrack in playlist.PlaylistTracks.ToList())
            {
                var existingTrack = await _context.Set<PlaylistTrack>().FindAsync(playlistTrack.Id);
                if (existingTrack != null)
                {
                    playlist.PlaylistTracks.Remove(playlistTrack);
                    playlist.PlaylistTracks.Add(existingTrack);
                }
            }

            await _dbSet.AddAsync(playlist);
        }
        else
        {
            _context.Entry(existingPlaylist).CurrentValues.SetValues(playlist);

            var existingTrackIds = existingPlaylist.PlaylistTracks.Select(t => t.Id).ToHashSet();

            foreach (var playlistTrack in playlist.PlaylistTracks)
            {
                if (existingTrackIds.Contains(playlistTrack.Id))
                {
                    var existingTrack = existingPlaylist.PlaylistTracks.First(t => t.Id == playlistTrack.Id);
                    _context.Entry(existingTrack).CurrentValues.SetValues(playlistTrack);
                }
                else
                {
                    var dbTrack = await _context.Set<PlaylistTrack>().FindAsync(playlistTrack.Id);
                    if (dbTrack != null)
                    {
                        existingPlaylist.PlaylistTracks.Add(dbTrack);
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
                           .Include(x => x.PlaylistTracks)
                           .OrderBy(x => x.Name)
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