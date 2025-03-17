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
            foreach (var playlistTrack in playlist.PlaylistTracks)
            {
                if (!_context.Entry(playlistTrack.Track).State.HasFlag(EntityState.Unchanged))
                {
                    _context.Entry(playlistTrack.Track).State = EntityState.Unchanged;
                }
            }

            await _dbSet.AddAsync(playlist);
        }
        else
        {
            _context.Entry(existingPlaylist).CurrentValues.SetValues(playlist);

            var existingTracksMap = existingPlaylist.PlaylistTracks.ToDictionary(t => t.Id);
            foreach (var playlistTrack in playlist.PlaylistTracks)
            {
                if (existingTracksMap.TryGetValue(playlistTrack.Id, out var existingTrack))
                {
                    _context.Entry(existingTrack).CurrentValues.SetValues(playlistTrack);
                }
                else
                {
                    if (!_context.Entry(playlistTrack.Track).State.HasFlag(EntityState.Unchanged))
                    {
                        _context.Entry(playlistTrack.Track).State = EntityState.Unchanged;
                    }
                    
                    existingPlaylist.PlaylistTracks.Add(playlistTrack);
                }
            }

            var tracksToRemove = existingPlaylist.PlaylistTracks
                .Where(t => playlist.PlaylistTracks.All(nt => nt.Id != t.Id))
                .ToList();

            foreach (var track in tracksToRemove)
            {
                _context.Remove(track);
            }
        }

        await _context.SaveChangesAsync();
    }

    
    public async Task<Playlist?> GetPlaylistByIdAsync(PlaylistId id)
    {
        return await _dbSet
            .Include(x => x.PlaylistTracks)
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == id);
    }

    public async Task<List<Playlist>> GetAllPlaylistsAsync()
    {
        return await _dbSet
            .Include(x => x.PlaylistTracks)
            .AsNoTracking()
            .ToListAsync();
    }

    public async IAsyncEnumerable<Playlist> GetAllPlaylistsAsyncEnumerable()
    {
        await foreach (var entity in _dbSet
                           .Include(x => x.PlaylistTracks)
                           .OrderBy(x => x.Name)
                           .AsNoTracking()
                           .AsAsyncEnumerable())
        {
            yield return entity;
        }
    }

    public async Task<Playlist?> FindPlaylistByNameAsync(string name)
    {
        return await _dbSet
            .Include(x => x.PlaylistTracks)
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.Name == name);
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