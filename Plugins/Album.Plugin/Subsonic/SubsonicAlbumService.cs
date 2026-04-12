// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Repository;
using Audora.Core;
using Audora.Core.TypedIds;
using Audora.Services.Subsonic;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin.Subsonic;

public class SubsonicAlbumService : ISubsonicLibraryService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ITrackStore _trackStore;

    public SubsonicAlbumService(IServiceScopeFactory scopeFactory, ITrackStore trackStore)
    {
        _scopeFactory = scopeFactory;
        _trackStore = trackStore;
    }

    public async Task<IReadOnlyList<SubsonicAlbumSummary>> GetAlbumListAsync(int size, int offset,
        string? musicFolderId = null)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<AlbumRepository>();

        var albums = await repo.GetAllAlbumsAsync();

        var subsonicSummaries = albums
            .OrderBy(a => a.Artist).ThenBy(a => a.Name)
            .Skip(offset)
            .Take(size)
            .Select(a => new SubsonicAlbumSummary(
                a.Id.ToString(),
                a.Name,
                a.Artist,
                a.Tracks.Count,
                (int)a.Tracks.Sum(t => t.Duration.TotalSeconds),
                a.Year))
            .ToList();

        return subsonicSummaries;
    }

    public async Task<(SubsonicAlbumSummary Album, IReadOnlyList<SubsonicSong> Songs)?> GetAlbumAsync(string albumId)
    {
        if (!AlbumId.TryParse(albumId, out var id))
        {
            return null;
        }

        await using var scope = _scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<AlbumRepository>();

        var album = await repo.GetAlbumByIdAsync(id);
        if (album is null)
        {
            return null;
        }

        var summary = new SubsonicAlbumSummary(
            album.Id.ToString(),
            album.Name,
            album.Artist,
            album.Tracks.Count,
            (int)album.Tracks.Sum(t => t.Duration.TotalSeconds),
            album.Year);

        var songs = album.OrderedTracks
            .Select(t => new SubsonicSong(
                t.Id.ToString(),
                t.Name,
                album.Artist,
                album.Id.ToString(),
                album.Artist,
                album.Name,
                album.Id.ToString(),
                _trackStore.ResolveTrackFilePath(t.Id) ?? t.FilePath,
                album.Year,
                (int)t.Duration.TotalSeconds))
            .ToList();

        return (summary, songs);
    }

    public async Task<IReadOnlyList<SubsonicSong>> SearchSongsAsync(string query, int count, int offset)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();

        var lower = query.ToLowerInvariant();

        var matches = await context.Set<Models.Album>()
            .Include(a => a.Tracks)
            .Where(a => a.Tracks.Any(t => t.Name.ToLower().Contains(lower)))
            .AsNoTracking()
            .ToListAsync();

        return matches
            .SelectMany(a => a.Tracks
                .Where(t => t.Name.ToLower().Contains(lower))
                .Select(t => new SubsonicSong(
                    t.Id.ToString(),
                    t.Name,
                    a.Artist,
                    a.Id.ToString(),
                    a.Artist,
                    a.Name,
                    a.Id.ToString(),
                    _trackStore.ResolveTrackFilePath(t.Id) ?? t.FilePath,
                    a.Year,
                    (int)t.Duration.TotalSeconds)))
            .Skip(offset)
            .Take(count)
            .ToList();
    }

    public async Task<SubsonicSong?> GetSongAsync(string songId)
    {
        if (!TrackId.TryParse(songId, out var trackId))
        {
            return null;
        }

        await using var scope = _scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();

        var album = await context.Set<Models.Album>()
            .Include(a => a.Tracks)
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Tracks.Any(t => t.Id == trackId));

        if (album is null)
        {
            return null;
        }

        var track = album.Tracks.FirstOrDefault(t => t.Id == trackId);
        if (track is null)
        {
            return null;
        }

        return new SubsonicSong(
            track.Id.ToString(),
            track.Name,
            album.Artist,
            album.Id.ToString(),
            album.Artist,
            album.Name,
            album.Id.ToString(),
            _trackStore.ResolveTrackFilePath(track.Id) ?? track.FilePath,
            album.Year,
            (int)track.Duration.TotalSeconds);
    }
}