// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Audora.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using Playlist.Plugin.Models;

namespace Playlist.Plugin.Repository;

internal class PlaylistRepository
{
    private readonly PlaylistContext _context;
    private readonly DbSet<Models.Playlist> _dbSet;

    public PlaylistRepository(PlaylistContext context)
    {
        _context = context;
        _dbSet = context.Set<Models.Playlist>();
    }

    public async Task AddOrUpdateAsync(Models.Playlist playlist)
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

            var newPlaylist = new Models.Playlist(playlist.Name)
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
                    existingTrack.Index = playlistTrack.Index;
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

    public async Task<Models.Playlist?> GetPlaylistByIdAsync(PlaylistId id)
    {
        return await _dbSet
            .Include(x => x.PlaylistTracks)
            .ThenInclude(pt => pt.Track)
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == id);
    }

    public async Task<List<Models.Playlist>> GetAllPlaylistsAsync()
    {
        return await _dbSet
            .Include(x => x.PlaylistTracks)
            .ThenInclude(pt => pt.Track)
            .AsNoTracking()
            .ToListAsync();
    }

    public async IAsyncEnumerable<Models.Playlist> GetAllPlaylistsAsyncEnumerable()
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

    public async Task<Models.Playlist?> FindPlaylistByNameAsync(string name)
    {
        return await _dbSet
            .Include(x => x.PlaylistTracks)
            .ThenInclude(pt => pt.Track)
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.Name == name);
    }

    public async Task<IReadOnlyList<PlaylistId>> RemoveTracksFromAllPlaylistsAsync(IReadOnlyList<TrackId> trackIds)
    {
        var affectedPlaylists = await _dbSet
            .Include(p => p.PlaylistTracks)
            .ThenInclude(pt => pt.Track)
            .Where(p => p.PlaylistTracks.Any(pt => trackIds.Contains(pt.Track.Id)))
            .ToListAsync();

        foreach (var playlist in affectedPlaylists)
        {
            playlist.PlaylistTracks.RemoveAll(pt => trackIds.Contains(pt.Track.Id));
        }

        await _context.SaveChangesAsync();
        return affectedPlaylists.ConvertAll(p => p.Id);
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