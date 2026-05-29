// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Models;
using Audora.Core.TypedIds;
using Microsoft.EntityFrameworkCore;

namespace Album.Plugin.Data.Repository;

internal interface IAlbumRepository
{
    Task<Artist> FindOrCreateArtistAsync(string name);
    Task<IReadOnlyList<TrackId>> AddOrUpdateAsync(Models.Album album);
    Task<Models.Album?> GetAlbumByIdAsync(AlbumId id);
    Task<List<Models.Album>> GetAllAlbumsAsync();
    IAsyncEnumerable<Models.Album> GetAllAlbumsAsyncEnumerable();
    Task<Models.Album?> FindAlbumByTagsAsync(string albumName, ArtistId artistId);
    Task<Models.Album?> FindAlbumByNameInDirectoryAsync(string albumName, string trackDirectory);
    void Detach(Models.Album album);
    Task<IReadOnlyList<TrackId>> RemoveStaleTracksAsync(AlbumId albumId, HashSet<string> currentRelativePaths);
    Task UpdateTrackDetailsAsync(TrackId trackId, string name, int index, int discNumber);
    Task UpdateTrackDurationAsync(TrackId trackId, TimeSpan duration);
    Task UpdateTrackMbRecordingIdAsync(TrackId trackId, string mbRecordingId);
    Task UpdateTrackFilePathsAsync(IReadOnlyDictionary<TrackId, string> newRelativePaths);
    Task<IReadOnlyList<TrackId>> DeleteAlbumAsync(AlbumId id);
    Task<Models.Album?> FindByReleaseGroupIdAsync(string mbReleaseGroupId);
    Task UpsertUnassignedTrackAsync(AlbumTrack track);
    Task<List<AlbumTrack>> GetUnassignedTracksAsync();
    Task MoveTracksToAlbumAsync(AlbumId targetAlbumId, IReadOnlyList<TrackId> trackIds);
    Task<IReadOnlyList<AlbumId>> DeleteEmptyAlbumsAsync();
}

internal class AlbumRepository : IAlbumRepository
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

        var tracked = artistSet.Local.FirstOrDefault(a => a.Name == name);
        if (tracked is not null)
        {
            return tracked;
        }

        var artist = await artistSet.FirstOrDefaultAsync(a => a.Name == name);
        if (artist is not null)
        {
            return artist;
        }

        artist = new Artist(name);
        await artistSet.AddAsync(artist);
        return artist;
    }

    public async Task<IReadOnlyList<TrackId>> AddOrUpdateAsync(Models.Album album)
    {
        var artist = await FindOrCreateArtistAsync(album.Artist);
        album.ArtistId = artist.Id;
        album.ArtistRef = artist;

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
            .FirstOrDefaultAsync(a => a.Name == albumName && a.ArtistId == artistId);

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
        {
            SyncArtistName(album);
        }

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

    public async Task UpdateTrackDetailsAsync(TrackId trackId, string name, int index, int discNumber)
    {
        var track = await _context.Set<AlbumTrack>().FirstOrDefaultAsync(t => t.Id == trackId);
        if (track is null)
        {
            return;
        }

        track.Name = name;
        track.Index = index;
        track.DiscNumber = discNumber;
        await _context.SaveChangesAsync();
    }

    public async Task UpdateTrackDurationAsync(TrackId trackId, TimeSpan duration)
    {
        var track = await _context.Set<AlbumTrack>().FirstOrDefaultAsync(t => t.Id == trackId);
        if (track is null)
        {
            return;
        }

        track.Duration = duration;
        await _context.SaveChangesAsync();
    }

    public async Task UpdateTrackMbRecordingIdAsync(TrackId trackId, string mbRecordingId)
    {
        var track = await _context.Set<AlbumTrack>().FirstOrDefaultAsync(t => t.Id == trackId);
        if (track is null)
        {
            return;
        }

        track.MbRecordingId = mbRecordingId;
        await _context.SaveChangesAsync();
    }

    public async Task UpdateTrackFilePathsAsync(IReadOnlyDictionary<TrackId, string> newRelativePaths)
    {
        var trackSet = _context.Set<AlbumTrack>();
        var ids = newRelativePaths.Keys.ToList();
        var tracks = await trackSet.Where(t => ids.Contains(t.Id)).ToListAsync();

        foreach (var track in tracks)
        {
            if (newRelativePaths.TryGetValue(track.Id, out var newPath))
            {
                track.FilePath = newPath;
            }
        }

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

    public async Task UpsertUnassignedTrackAsync(AlbumTrack track)
    {
        var trackSet = _context.Set<AlbumTrack>();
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

    public async Task<List<AlbumTrack>> GetUnassignedTracksAsync()
    {
        var assignedTrackIds = _context.Set<Models.Album>()
            .SelectMany(a => a.Tracks)
            .Select(t => t.Id);

        return await _context.Set<AlbumTrack>()
            .Where(t => !assignedTrackIds.Contains(t.Id))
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

        // 1. Handle tracks currently in OTHER valid albums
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

        // 2. Handle the "Ghosts" and the "Clean" Unassigned
        // We look for ANY track in our list that isn't already in the target 
        // and isn't currently sitting in another loaded source album.
        var processedIds = sourceAlbums.SelectMany(a => a.Tracks.Select(t => t.Id)).ToHashSet();
        var remainingIds = trackIds.Where(id => !processedIds.Contains(id)).ToList();

        if (remainingIds.Any())
        {
            var remainingTracks = await _context.Set<AlbumTrack>()
                .Where(t => remainingIds.Contains(t.Id))
                .ToListAsync();

            foreach (var track in remainingTracks)
            {
                // This is the critical "Hack-Buster":
                // Wipe whatever is in the shadow property (Ghost ID or Null) 
                // to force EF to see this as a fresh assignment.
                _context.Entry(track).Property("AlbumId").CurrentValue = null;

                targetAlbum.Tracks.Add(track);
            }
        }

        await _context.SaveChangesAsync();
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