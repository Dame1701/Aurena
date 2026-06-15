// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;
using Aurena.Playlists.Models;
using Microsoft.EntityFrameworkCore;

namespace Aurena.Playlists.Repository;

// Write methods stage; the caller commits via IUnitOfWork<PlaylistContext>.
internal class PlaylistRepository
{
    private readonly PlaylistContext _context;
    private readonly DbSet<Playlist> _dbSet;

    public PlaylistRepository(PlaylistContext context)
    {
        _context = context;
        _dbSet = context.Set<Playlist>();
    }

    // Returns true when the playlist did not exist and was inserted, false when an existing row was
    // updated — so a caller can tell an add from an update without a second existence query. Stages only;
    // the caller commits via IUnitOfWork.
    public async Task<bool> AddOrUpdateAsync(Playlist playlist)
    {
        var playlistToUpdate = await _dbSet
            .Include(a => a.PlaylistTracks)
            .FirstOrDefaultAsync(a => a.Id == playlist.Id);

        if (playlistToUpdate == null)
        {
            playlist.Version = Guid.NewGuid();
            var newPlaylist = new Playlist(playlist.Name)
            {
                Id = playlist.Id,
                Version = playlist.Version,
                ArtworkPath = playlist.ArtworkPath,
                DefinitionJson = playlist.DefinitionJson,
                PlaylistTracks = playlist.PlaylistTracks
                    .Select(pt => pt.CopyPersistent())
                    .ToList()
            };
            _dbSet.Add(newPlaylist);
            return true;
        }
        else
        {
            _context.Entry(playlistToUpdate).CurrentValues.SetValues(playlist);

            // Optimistic concurrency: compare against the version the caller loaded (carried on the
            // incoming playlist), not the row we just re-read — otherwise a write that landed between
            // our read and save would go undetected. Stamp a fresh version on success and write it back
            // so the caller's in-memory copy stays current. A caller that supplied no version (Empty)
            // opts out of the check (last-write-wins) rather than always conflicting against the row.
            var versionProperty = _context.Entry(playlistToUpdate).Property(p => p.Version);
            if (playlist.Version != Guid.Empty)
            {
                versionProperty.OriginalValue = playlist.Version;
            }

            var newVersion = Guid.NewGuid();
            versionProperty.CurrentValue = newVersion;
            playlist.Version = newVersion;

            var existingTracksMap = playlistToUpdate.PlaylistTracks.ToDictionary(t => t.Id);
            var updatedPlaylistTracks = new List<PlaylistTrack>();

            foreach (var playlistTrack in playlist.PlaylistTracks)
            {
                if (existingTracksMap.TryGetValue(playlistTrack.Id, out var existingTrack))
                {
                    existingTrack.Index = playlistTrack.Index;
                    existingTrack.Name = playlistTrack.Name;
                    existingTrack.ArtistName = playlistTrack.ArtistName;
                    existingTrack.AlbumName = playlistTrack.AlbumName;
                    existingTrack.DurationTicks = playlistTrack.DurationTicks;
                    existingTrack.TrackNumber = playlistTrack.TrackNumber;
                    updatedPlaylistTracks.Add(existingTrack);
                }
                else
                {
                    updatedPlaylistTracks.Add(playlistTrack.CopyPersistent());
                }
            }

            playlistToUpdate.PlaylistTracks.Clear();
            playlistToUpdate.PlaylistTracks.AddRange(updatedPlaylistTracks);
            return false;
        }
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

    // Manual playlists holding at least one row whose denormalised display columns were never populated
    // (rows created before the columns existed). Tracked (not AsNoTracking) so the caller can fill the
    // columns and commit. Smart playlists store no rows, so they're naturally excluded.
    public async Task<List<Playlist>> GetPlaylistsNeedingDisplayBackfillAsync()
    {
        return await _dbSet
            .Include(x => x.PlaylistTracks)
            .Where(p => p.PlaylistTracks.Any(pt => pt.Name == string.Empty))
            .ToListAsync();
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

        // The playlists referencing any removed track, fetched as ids only — no need to hydrate every
        // affected playlist's full track list just to prune a few rows (the old Include scaled with each
        // playlist's total tracks rather than the few being removed).
        var affectedPlaylists = await _dbSet
            .Where(p => p.PlaylistTracks.Any(pt => trackIdStrings.Contains(pt.TrackId)))
            .Select(p => p.Id)
            .ToListAsync();

        // Stage the matching join rows for deletion; the TrackId index makes this a seek. Stage only — the
        // caller commits via IUnitOfWork.
        var tracksToRemove = await _context.Set<PlaylistTrack>()
            .Where(pt => trackIdStrings.Contains(pt.TrackId))
            .ToListAsync();
        _context.Set<PlaylistTrack>().RemoveRange(tracksToRemove);

        return affectedPlaylists;
    }

    public async Task DeletePlaylistAsync(PlaylistId id)
    {
        var playlist = await _dbSet.FindAsync(id);
        if (playlist == null)
        {
            return;
        }

        _dbSet.Remove(playlist);
    }
}