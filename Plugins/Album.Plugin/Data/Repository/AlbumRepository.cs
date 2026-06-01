// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Linq.Expressions;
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
    IAsyncEnumerable<Models.Album> GetAllAlbumsAsyncEnumerable(AlbumSortMode mode, bool descending);
    Task BackfillSortKeysAsync();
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

        artist = new Artist(name) { SortName = AlbumSortKey.For(name) };
        await artistSet.AddAsync(artist);
        return artist;
    }

    public async Task<IReadOnlyList<TrackId>> AddOrUpdateAsync(Models.Album album)
    {
        var artist = await FindOrCreateArtistAsync(album.Artist);
        album.ArtistId = artist.Id;
        album.ArtistRef = artist;
        album.SortName = AlbumSortKey.For(album.Name);

        foreach (var track in album.Tracks)
        {
            track.AlbumId = album.Id;
        }

        var existingAlbum = await AlbumsWithIncludes()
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

    public Task<Models.Album?> GetAlbumByIdAsync(AlbumId id)
    {
        return FindAlbumAsync(a => a.Id == id);
    }

    public async Task<List<Models.Album>> GetAllAlbumsAsync()
    {
        var albums = await AlbumsWithIncludes().ToListAsync();
        albums.ForEach(SyncArtistName);
        return albums;
    }

    public async IAsyncEnumerable<Models.Album> GetAllAlbumsAsyncEnumerable(AlbumSortMode mode, bool descending)
    {
        await foreach (var album in OrderAlbums(AlbumsWithIncludes(), mode, descending)
                           .AsNoTracking()
                           .AsAsyncEnumerable())
        {
            SyncArtistName(album);
            yield return album;
        }
    }

    private static IQueryable<Models.Album> OrderAlbums(IQueryable<Models.Album> query, AlbumSortMode mode,
        bool descending)
    {
        return mode switch
        {
            AlbumSortMode.Artist => descending
                ? query.OrderByDescending(a => a.ArtistRef!.SortName).ThenBy(a => a.Year).ThenBy(a => a.Disc)
                : query.OrderBy(a => a.ArtistRef!.SortName).ThenBy(a => a.Year).ThenBy(a => a.Disc),
            AlbumSortMode.Year => descending
                ? query.OrderByDescending(a => a.Year)
                : query.OrderBy(a => a.Year),
            AlbumSortMode.DateAdded => descending
                ? query.OrderByDescending(a => a.DateAdded)
                : query.OrderBy(a => a.DateAdded),
            _ => descending
                ? query.OrderByDescending(a => a.SortName).ThenBy(a => a.Year).ThenBy(a => a.Disc)
                : query.OrderBy(a => a.SortName).ThenBy(a => a.Year).ThenBy(a => a.Disc)
        };
    }

    public async Task BackfillSortKeysAsync()
    {
        var artists = await _context.Set<Artist>().Where(a => a.SortName == string.Empty).ToListAsync();
        foreach (var artist in artists)
        {
            artist.SortName = AlbumSortKey.For(artist.Name);
        }

        var albums = await _dbSet.Where(a => a.SortName == string.Empty).ToListAsync();
        foreach (var album in albums)
        {
            album.SortName = AlbumSortKey.For(album.Name);
        }

        if (artists.Count > 0 || albums.Count > 0)
        {
            await _context.SaveChangesAsync();
        }
    }

    public Task<Models.Album?> FindAlbumByTagsAsync(string albumName, ArtistId artistId)
    {
        return FindAlbumAsync(a => a.Name == albumName && a.ArtistId == artistId);
    }

    public Task<Models.Album?> FindAlbumByNameInDirectoryAsync(string albumName, string trackDirectory)
    {
        var prefix = trackDirectory + "/";
        return FindAlbumAsync(a => a.Name == albumName && a.Tracks.Any(t => t.FilePath.StartsWith(prefix)));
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

    public Task UpdateTrackDetailsAsync(TrackId trackId, string name, int index, int discNumber)
    {
        return UpdateTrackAsync(trackId, track =>
        {
            track.Name = name;
            track.Index = index;
            track.DiscNumber = discNumber;
        });
    }

    public Task UpdateTrackDurationAsync(TrackId trackId, TimeSpan duration)
    {
        return UpdateTrackAsync(trackId, track => track.Duration = duration);
    }

    public Task UpdateTrackMbRecordingIdAsync(TrackId trackId, string mbRecordingId)
    {
        return UpdateTrackAsync(trackId, track => track.MbRecordingId = mbRecordingId);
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

    public Task<Models.Album?> FindByReleaseGroupIdAsync(string mbReleaseGroupId)
    {
        return FindAlbumAsync(a => a.MbReleaseGroupId == mbReleaseGroupId);
    }

    private IQueryable<Models.Album> AlbumsWithIncludes()
    {
        return _dbSet.Include(a => a.Tracks).Include(a => a.ArtistRef);
    }

    private async Task<Models.Album?> FindAlbumAsync(Expression<Func<Models.Album, bool>> predicate)
    {
        var album = await AlbumsWithIncludes().FirstOrDefaultAsync(predicate);
        if (album is not null)
        {
            SyncArtistName(album);
        }

        return album;
    }

    private async Task UpdateTrackAsync(TrackId trackId, Action<AlbumTrack> mutate)
    {
        var track = await _context.Set<AlbumTrack>().FirstOrDefaultAsync(t => t.Id == trackId);
        if (track is null)
        {
            return;
        }

        mutate(track);
        await _context.SaveChangesAsync();
    }

    private static void SyncArtistName(Models.Album album)
    {
        album.Artist = album.ArtistRef?.Name ?? string.Empty;
    }
}