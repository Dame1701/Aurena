// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Models;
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
            return artist;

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
            .Include(a => a.MediaPool)
            .FirstOrDefaultAsync(a => a.Id == id);

        if (album is not null) SyncArtistName(album);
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
                           .Include(a => a.MediaPool)
                           .OrderBy(e => e.Name)
                           .AsNoTracking()
                           .AsAsyncEnumerable())
        {
            SyncArtistName(album);
            yield return album;
        }
    }

    public async Task<Models.Album?> FindAlbumByNameAsync(string name)
    {
        var album = await _dbSet
            .Include(a => a.Tracks)
            .Include(a => a.ArtistRef)
            .SingleOrDefaultAsync(a => a.Name == name);

        if (album is not null) SyncArtistName(album);
        return album;
    }

    public async Task<Models.Album?> FindAlbumByNameInPoolAsync(string name, Guid poolId)
    {
        var album = await _dbSet
            .Include(a => a.Tracks)
            .Include(a => a.ArtistRef)
            .SingleOrDefaultAsync(a => a.Name == name && a.MediaPoolId == poolId);

        if (album is not null) SyncArtistName(album);
        return album;
    }

    public async Task<Models.Album?> FindAlbumByDirectoryAsync(string relativeDir, Guid poolId)
    {
        var album = await _dbSet
            .Include(a => a.Tracks)
            .Include(a => a.ArtistRef)
            .Include(a => a.MediaPool)
            .SingleOrDefaultAsync(a => a.DirectoryPath == relativeDir && a.MediaPoolId == poolId);

        if (album is not null) SyncArtistName(album);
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

    public async Task<IReadOnlyList<TrackId>> RemoveStaleTracksAsync(AlbumId albumId, HashSet<string?> currentFileNames)
    {
        var album = await _dbSet.Include(a => a.Tracks).FirstOrDefaultAsync(a => a.Id == albumId);
        if (album is null)
        {
            return [];
        }

        var stale = album.Tracks.Where(t => !currentFileNames.Contains(t.FilePath)).ToList();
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

    private static void SyncArtistName(Models.Album album)
    {
        album.Artist = album.ArtistRef?.Name ?? string.Empty;
    }
}
