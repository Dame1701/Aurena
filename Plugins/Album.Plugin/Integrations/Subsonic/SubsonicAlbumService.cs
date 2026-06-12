// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Repository;
using Audora.Core;
using Audora.Core.Subsonic;
using Audora.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Integrations.Subsonic;

internal class SubsonicAlbumService(IServiceScopeFactory scopeFactory, IMediaPoolService mediaPoolService)
    : ISubsonicLibraryService
{
    public async Task<IReadOnlyList<SubsonicAlbumSummary>> GetAlbumListAsync(
        int size, int offset, string? musicFolderId = null)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();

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

        await using var scope = scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();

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
                mediaPoolService.ResolvePath(t),
                album.Year,
                (int)t.Duration.TotalSeconds))
            .ToList();

        return (summary, songs);
    }

    public async Task<IReadOnlyList<SubsonicSong>> SearchSongsAsync(string query, int count, int offset)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();

        var lower = query.ToLowerInvariant();

        var matches = await context.Set<Models.Album>()
            .Include(a => a.Tracks)
            .Include(a => a.ArtistRef)
            .Where(a => a.Tracks.Any(t => t.Name.ToLower().Contains(lower)))
            .AsNoTracking()
            .ToListAsync();

        // Artist is [NotMapped] and lives on the ArtistRef FK, so hydrate it before mapping.
        foreach (var match in matches)
        {
            match.Artist = match.ArtistRef?.Name ?? string.Empty;
        }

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
                    mediaPoolService.ResolvePath(t),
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

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();

        var album = await context.Set<Models.Album>()
            .Include(a => a.Tracks)
            .Include(a => a.ArtistRef)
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

        // Artist is [NotMapped] and lives on the ArtistRef FK, so hydrate it before mapping.
        album.Artist = album.ArtistRef?.Name ?? string.Empty;

        return new SubsonicSong(
            track.Id.ToString(),
            track.Name,
            album.Artist,
            album.Id.ToString(),
            album.Artist,
            album.Name,
            album.Id.ToString(),
            mediaPoolService.ResolvePath(track),
            album.Year,
            (int)track.Duration.TotalSeconds);
    }
}