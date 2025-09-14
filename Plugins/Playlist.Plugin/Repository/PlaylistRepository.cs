// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Audora.Core.Repositories;
using Audora.Core.TypedIds;
using Microsoft.EntityFrameworkCore;

namespace Playlist.Plugin.Repository;

internal class PlaylistRepository : IPlaylistRepository
{
    private readonly PlaylistContext _context;
    private readonly DbSet<Audora.Core.Models.Playlist> _dbSet;

    public PlaylistRepository(PlaylistContext context)
    {
        _context = context;
        _context.Database.EnsureCreated();
        _dbSet = context.Set<Audora.Core.Models.Playlist>();
    }

    public async Task AddOrUpdateAsync(Audora.Core.Models.Playlist playlist)
    {
        var playlistToUpdate = await _dbSet
            .Include(a => a.PlaylistTracks)
            .ThenInclude(pt => pt.Track)
            .FirstOrDefaultAsync(a => a.Id == playlist.Id);

        if (playlistToUpdate == null)
        {
            var playlistTracks = new List<PlaylistTrack>();

            foreach (var playlistTrack in playlist.PlaylistTracks)
            {
                var trackedTrack = _context.Set<Track>().Local.FirstOrDefault(t => t.Id == playlistTrack.Track.Id);
                var trackToUse = trackedTrack ?? playlistTrack.Track;

                if (trackedTrack == null)
                {
                    _context.Attach(trackToUse);
                }

                playlistTracks.Add(playlistTrack);
            }

            var newPlaylist = new Audora.Core.Models.Playlist(playlist.Name)
            {
                Id = playlist.Id,
                Artist = playlist.Artist,
                ArtworkPath = playlist.ArtworkPath,
                PlaylistTracks = playlistTracks
            };

            await _dbSet.AddAsync(newPlaylist);
        }
        else
        {
            _context.Entry(playlistToUpdate).CurrentValues.SetValues(playlist);

            var existingTracksMap = playlistToUpdate.PlaylistTracks.ToDictionary(t => t.Id);
            var updatedPlaylistTracks = new List<PlaylistTrack>();

            foreach (var playlistTrack in playlist.PlaylistTracks)
            {
                if (existingTracksMap.TryGetValue(playlistTrack.Id, out var existingTrack))
                {
                    updatedPlaylistTracks.Add(existingTrack);
                }
                else
                {
                    var trackedTrack = _context.Set<Track>().Local.FirstOrDefault(t => t.Id == playlistTrack.Track.Id);
                    var attachedTrack = trackedTrack ?? playlistTrack.Track;

                    if (trackedTrack == null)
                    {
                        _context.Attach(attachedTrack);
                    }

                    updatedPlaylistTracks.Add(new PlaylistTrack(attachedTrack) { Id = playlistTrack.Id });
                }
            }

            playlistToUpdate.PlaylistTracks.Clear();
            playlistToUpdate.PlaylistTracks.AddRange(updatedPlaylistTracks);
        }

        await _context.SaveChangesAsync();
    }
    
    public async Task<Audora.Core.Models.Playlist?> GetPlaylistByIdAsync(PlaylistId id)
    {
        return await _dbSet
            .Include(x => x.PlaylistTracks)
            .ThenInclude(pt => pt.Track)
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == id);
    }

    public async Task<List<Audora.Core.Models.Playlist>> GetAllPlaylistsAsync()
    {
        return await _dbSet
            .Include(x => x.PlaylistTracks)
            .ThenInclude(pt => pt.Track)
            .AsNoTracking()
            .ToListAsync();
    }

    public async IAsyncEnumerable<Audora.Core.Models.Playlist> GetAllPlaylistsAsyncEnumerable()
    {
        await foreach (var entity in _dbSet
                           .Include(x => x.PlaylistTracks)
                           .ThenInclude(pt => pt.Track)
                           .OrderBy(x => x.Name)
                           .AsNoTracking()
                           .AsAsyncEnumerable())
        {
            yield return entity;
        }
    }

    public async Task<Audora.Core.Models.Playlist?> FindPlaylistByNameAsync(string name)
    {
        return await _dbSet
            .Include(x => x.PlaylistTracks)
            .ThenInclude(pt => pt.Track)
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