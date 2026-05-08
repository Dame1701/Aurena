// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;
using Audora.Playlists.Models;
using Microsoft.EntityFrameworkCore;

namespace Audora.Playlists.Repository;

internal class PlaylistRepository
{
    private readonly PlaylistContext _context;
    private readonly DbSet<Playlist> _dbSet;

    public PlaylistRepository(PlaylistContext context)
    {
        _context = context;
        _dbSet = context.Set<Playlist>();
    }

    public async Task AddOrUpdateAsync(Playlist playlist)
    {
        var playlistToUpdate = await _dbSet
            .Include(a => a.PlaylistTracks)
            .FirstOrDefaultAsync(a => a.Id == playlist.Id);

        if (playlistToUpdate == null)
        {
            var newPlaylist = new Playlist(playlist.Name)
            {
                Id = playlist.Id,
                Artist = playlist.Artist,
                ArtworkPath = playlist.ArtworkPath,
                PlaylistTracks = playlist.PlaylistTracks
                    .Select(pt => new PlaylistTrack(pt.SourceId, pt.TrackId) { Id = pt.Id, Index = pt.Index })
                    .ToList()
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
                    updatedPlaylistTracks.Add(
                        new PlaylistTrack(playlistTrack.SourceId, playlistTrack.TrackId)
                        {
                            Id = playlistTrack.Id,
                            Index = playlistTrack.Index
                        });
                }
            }

            playlistToUpdate.PlaylistTracks.Clear();
            playlistToUpdate.PlaylistTracks.AddRange(updatedPlaylistTracks);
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

    public async Task<IReadOnlyList<PlaylistId>> RemoveTracksFromAllPlaylistsAsync(IReadOnlyList<TrackId> trackIds)
    {
        var trackIdStrings = trackIds.Select(t => t.ToString()).ToList();
        var affectedPlaylists = await _dbSet
            .Include(p => p.PlaylistTracks)
            .Where(p => p.PlaylistTracks.Any(pt => trackIdStrings.Contains(pt.TrackId)))
            .ToListAsync();

        foreach (var playlist in affectedPlaylists)
        {
            playlist.PlaylistTracks.RemoveAll(pt => trackIdStrings.Contains(pt.TrackId));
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