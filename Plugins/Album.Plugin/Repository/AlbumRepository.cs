// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Models;
using Audora.Core.Models;
using Audora.Core.TypedIds;
using Microsoft.EntityFrameworkCore;

namespace Album.Plugin.Repository;

internal class AlbumRepository
{
    private readonly AlbumContext _context;
    private readonly DbSet<Models.Album> _dbSet;

    public AlbumRepository(AlbumContext context)
    {
        _context = context;
        _dbSet = context.Set<Models.Album>();
    }

    public async Task<Artist> FindOrCreateArtistAsync(string name)
    {
        var artistSet = _context.Set<Artist>();
        var artist = await artistSet.FirstOrDefaultAsync(a => a.Name == name);
        if (artist is not null)
        {
            return artist;
        }

        artist = new Artist(name);
        await artistSet.AddAsync(artist);
        await _context.SaveChangesAsync();
        return artist;
    }

    public async Task<IReadOnlyList<TrackId>> AddOrUpdateAsync(Models.Album album)
    {
        var artist = await FindOrCreateArtistAsync(album.Artist);
        album.ArtistId = artist.Id;

        var existingAlbum = await _dbSet
            .Include(a => a.Tracks)
            .Include(a => a.ArtistRef)
            .FirstOrDefaultAsync(a => a.Id == album.Id);

        if (existingAlbum == null)
        {
            await _dbSet.AddAsync(album);
            await _context.SaveChangesAsync();
            return [];
        }

        _context.Entry(existingAlbum).CurrentValues.SetValues(album);

        foreach (var track in album.Tracks)
        {
            var existingTrack = existingAlbum.Tracks.FirstOrDefault(t => t.Id == track.Id);
            if (existingTrack is null)
            {
                existingAlbum.Tracks.Add(track);
            }
            else
            {
                _context.Entry(existingTrack).CurrentValues.SetValues(track);
            }
        }

        var tracksToRemove = existingAlbum.Tracks
            .Where(t => album.Tracks.All(nt => nt.Id != t.Id))
            .ToList();

        foreach (var track in tracksToRemove)
        {
            _context.Remove(track);
        }

        await _context.SaveChangesAsync();
        return tracksToRemove.ConvertAll(t => t.Id);
    }

    public async Task<Models.Album?> GetAlbumByIdAsync(AlbumId id)
    {
        var album = await _dbSet
            .Include(a => a.Tracks)
            .Include(a => a.ArtistRef)
            .FirstOrDefaultAsync(a => a.Id == id);

        if (album is not null)
        {
            SyncArtistName(album);
        }

        return album;
    }

    public async Task<List<Models.Album>> GetAllAlbumsAsync()
    {
        var albums = await _dbSet
            .Include(a => a.Tracks)
            .Include(a => a.ArtistRef)
            .ToListAsync();

        albums.ForEach(SyncArtistName);
        return albums;
    }

    public async IAsyncEnumerable<Models.Album> GetAllAlbumsAsyncEnumerable()
    {
        await foreach (var album in _dbSet
                           .Include(a => a.Tracks)
                           .Include(a => a.ArtistRef)
                           .OrderBy(e => e.Name)
                           .AsNoTracking()
                           .AsAsyncEnumerable())
        {
            SyncArtistName(album);
            yield return album;
        }
    }

    public async Task<Models.Album?> FindAlbumByTagsAsync(string albumName, ArtistId artistId)
    {
        var album = await _dbSet
            .Include(a => a.Tracks)
            .Include(a => a.ArtistRef)
            .SingleOrDefaultAsync(a => a.Name == albumName && a.ArtistId == artistId);

        if (album is not null)
        {
            SyncArtistName(album);
        }

        return album;
    }

    public async Task<Models.Album?> FindAlbumByNameInDirectoryAsync(string albumName, string trackDirectory)
    {
        var prefix = trackDirectory + "/";
        var album = await _dbSet
            .Include(a => a.Tracks)
            .Include(a => a.ArtistRef)
            .Where(a => a.Name == albumName && a.Tracks.Any(t => t.FilePath.StartsWith(prefix)))
            .FirstOrDefaultAsync();

        if (album is not null)
            SyncArtistName(album);

        return album;
    }

    public void Detach(Models.Album album)
    {
        foreach (var track in album.Tracks)
        {
            _context.Entry(track).State = EntityState.Detached;
        }

        _context.Entry(album).State = EntityState.Detached;
    }

    public async Task<IReadOnlyList<TrackId>> RemoveStaleTracksAsync(AlbumId albumId,
        HashSet<string> currentRelativePaths)
    {
        var album = await _dbSet.Include(a => a.Tracks).FirstOrDefaultAsync(a => a.Id == albumId);
        if (album is null)
        {
            return [];
        }

        var stale = album.Tracks.Where(t => !currentRelativePaths.Contains(t.FilePath)).ToList();
        foreach (var track in stale)
        {
            _context.Remove(track);
        }

        if (stale.Count > 0)
        {
            await _context.SaveChangesAsync();
        }

        return stale.ConvertAll(t => t.Id);
    }

    public async Task UpdateTrackMbRecordingIdAsync(TrackId trackId, string mbRecordingId)
    {
        var track = await _context.Set<Track>().FirstOrDefaultAsync(t => t.Id == trackId);
        if (track is null)
        {
            return;
        }

        track.MbRecordingId = mbRecordingId;
        await _context.SaveChangesAsync();
    }

    public async Task<IReadOnlyList<TrackId>> DeleteAlbumAsync(AlbumId id)
    {
        var album = await _dbSet.Include(a => a.Tracks).FirstOrDefaultAsync(a => a.Id == id);
        if (album == null)
        {
            return [];
        }

        var removedTrackIds = album.Tracks.ConvertAll(t => t.Id);
        _dbSet.Remove(album);
        await _context.SaveChangesAsync();
        return removedTrackIds;
    }

    public async Task<Models.Album?> FindByReleaseGroupIdAsync(string mbReleaseGroupId)
    {
        var album = await _dbSet
            .Include(a => a.Tracks)
            .Include(a => a.ArtistRef)
            .FirstOrDefaultAsync(a => a.MbReleaseGroupId == mbReleaseGroupId);

        if (album is not null)
        {
            SyncArtistName(album);
        }

        return album;
    }

    public async Task UpsertUnassignedTrackAsync(Track track)
    {
        var trackSet = _context.Set<Track>();
        var existing = await trackSet.FirstOrDefaultAsync(t =>
            t.FilePath == track.FilePath && t.MediaPoolId == track.MediaPoolId);

        if (existing is null)
        {
            await trackSet.AddAsync(track);
        }
        else
        {
            existing.Name = track.Name;
            existing.Index = track.Index;
            existing.DiscNumber = track.DiscNumber;
            existing.Duration = track.Duration;
            existing.MbRecordingId = track.MbRecordingId;
        }

        await _context.SaveChangesAsync();
    }

    public async Task<List<Track>> GetUnassignedTracksAsync()
    {
        return await _context.Set<Track>()
            .Where(t => EF.Property<AlbumId?>(t, "AlbumId") == null)
            .ToListAsync();
    }

    public async Task MoveTracksToAlbumAsync(AlbumId targetAlbumId, IReadOnlyList<TrackId> trackIds)
    {
        var targetAlbum = await _dbSet
            .Include(a => a.Tracks)
            .FirstOrDefaultAsync(a => a.Id == targetAlbumId);

        if (targetAlbum is null)
        {
            return;
        }

        // Move tracks currently owned by other albums
        var sourceAlbums = await _dbSet
            .Include(a => a.Tracks)
            .Where(a => a.Tracks.Any(t => trackIds.Contains(t.Id)))
            .ToListAsync();

        foreach (var source in sourceAlbums)
        {
            var toMove = source.Tracks.Where(t => trackIds.Contains(t.Id)).ToList();
            foreach (var track in toMove)
            {
                source.Tracks.Remove(track);
                targetAlbum.Tracks.Add(track);
            }
        }

        // Also claim any unassigned tracks (null AlbumId shadow FK)
        var assignedIds = sourceAlbums.SelectMany(a => a.Tracks.Select(t => t.Id)).ToHashSet();
        var unassigned = await _context.Set<Track>()
            .Where(t => trackIds.Contains(t.Id) && EF.Property<AlbumId?>(t, "AlbumId") == null)
            .ToListAsync();

        foreach (var track in unassigned)
        {
            targetAlbum.Tracks.Add(track);
        }

        await _context.SaveChangesAsync();
    }

    public async Task<IReadOnlyList<AlbumId>> ClearAllAlbumsAsync()
    {
        var ids = await _dbSet.Select(a => a.Id).ToListAsync();
        if (ids.Count == 0)
        {
            return ids;
        }

        await _context.Database.ExecuteSqlRawAsync("UPDATE Alb_AlbumTrack SET AlbumId = NULL");
        await _context.Database.ExecuteSqlRawAsync("DELETE FROM Alb_Album");

        return ids;
    }

    public async Task<IReadOnlyList<AlbumId>> DeleteEmptyAlbumsAsync()
    {
        var empty = await _dbSet
            .Include(a => a.Tracks)
            .Where(a => !a.Tracks.Any())
            .ToListAsync();

        if (empty.Count == 0)
        {
            return [];
        }

        _dbSet.RemoveRange(empty);
        await _context.SaveChangesAsync();
        return empty.ConvertAll(a => a.Id);
    }

    private static void SyncArtistName(Models.Album album)
    {
        album.Artist = album.ArtistRef?.Name ?? string.Empty;
    }
}