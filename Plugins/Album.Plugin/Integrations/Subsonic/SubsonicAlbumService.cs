// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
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
        string type, int size, int offset, string? genre = null, int? fromYear = null, int? toYear = null)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var albums = await LoadAlbumsAsync(scope);

        IEnumerable<Models.Album> ordered = type switch
        {
            "newest" or "recent" => albums.OrderByDescending(a => a.DateAdded),
            "alphabeticalByArtist" => albums.OrderBy(a => a.Artist).ThenBy(a => a.Name),
            "random" => albums.OrderBy(_ => Guid.NewGuid()),
            "byYear" => OrderByYear(albums, fromYear, toYear),
            "byGenre" => albums
                .Where(a => genre is not null && a.Genres.Contains(genre, StringComparer.OrdinalIgnoreCase))
                .OrderBy(a => a.Name),
            _ => albums.OrderBy(a => a.Name)
        };

        return ordered.Skip(offset).Take(size).Select(MapSummary).ToList();
    }

    public async Task<(SubsonicAlbumSummary Album, IReadOnlyList<SubsonicSong> Songs)?> GetAlbumAsync(string albumId)
    {
        if (!AlbumId.TryParse(albumId, out var id))
        {
            return null;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var album = await AlbumsWithIncludes(scope)
            .FirstOrDefaultAsync(a => a.Id == id);
        if (album is null)
        {
            return null;
        }

        HydrateArtist(album);
        return (MapSummary(album), album.OrderedTracks.Select(t => MapSong((Models.AlbumTrack)t, album)).ToList());
    }

    public async Task<IReadOnlyList<SubsonicSong>> SearchSongsAsync(string query, int count, int offset)
    {
        if (count <= 0)
        {
            return [];
        }

        var lower = NormalizeQuery(query);
        var matchAll = lower.Length == 0;
        await using var scope = scopeFactory.CreateAsyncScope();

        var matches = await AlbumsWithIncludes(scope)
            .Where(a => matchAll || a.Tracks.Any(t => t.Name.ToLower().Contains(lower)))
            .OrderBy(a => a.Name)
            .ToListAsync();

        return matches
            .SelectMany(album =>
            {
                HydrateArtist(album);
                return album.OrderedTracks
                    .Cast<Models.AlbumTrack>()
                    .Where(t => matchAll || t.Name.ToLowerInvariant().Contains(lower))
                    .Select(t => MapSong(t, album));
            })
            .Skip(offset)
            .Take(count)
            .ToList();
    }

    public async Task<IReadOnlyList<SubsonicAlbumSummary>> SearchAlbumsAsync(string query, int count, int offset)
    {
        if (count <= 0)
        {
            return [];
        }

        var lower = NormalizeQuery(query);
        var matchAll = lower.Length == 0;
        await using var scope = scopeFactory.CreateAsyncScope();
        var albums = await LoadAlbumsAsync(scope);

        return albums
            .Where(a => matchAll
                        || a.Name.ToLowerInvariant().Contains(lower)
                        || a.Artist.ToLowerInvariant().Contains(lower))
            .OrderBy(a => a.Name)
            .Skip(offset)
            .Take(count)
            .Select(MapSummary)
            .ToList();
    }

    public async Task<IReadOnlyList<SubsonicArtist>> SearchArtistsAsync(string query, int count, int offset)
    {
        if (count <= 0)
        {
            return [];
        }

        var lower = NormalizeQuery(query);
        var matchAll = lower.Length == 0;
        var artists = await GetArtistsAsync();
        return artists
            .Where(a => matchAll || a.Name.ToLowerInvariant().Contains(lower))
            .Skip(offset)
            .Take(count)
            .ToList();
    }

    // Subsonic clients enumerate the whole library by "searching for everything": Symfonium sends
    // query="" (literally two double-quote characters, URL-encoded as %22%22), others send an empty
    // string or "*". Strip wrapping quotes/stars and whitespace; an empty result means match-all.
    private static string NormalizeQuery(string query)
    {
        return query.Trim().Trim('"', '*').Trim().ToLowerInvariant();
    }

    public async Task<SubsonicSong?> GetSongAsync(string songId)
    {
        if (!TrackId.TryParse(songId, out var trackId))
        {
            return null;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var album = await AlbumsWithIncludes(scope)
            .FirstOrDefaultAsync(a => a.Tracks.Any(t => t.Id == trackId));
        var track = album?.Tracks.FirstOrDefault(t => t.Id == trackId);
        if (album is null || track is null)
        {
            return null;
        }

        HydrateArtist(album);
        return MapSong(track, album);
    }

    public async Task<IReadOnlyList<SubsonicArtist>> GetArtistsAsync()
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();

        // Derive the artist list from albums so only artists that actually own albums appear, each with
        // an accurate album count. ArtistRef carries the name (Album.Artist is [NotMapped]).
        var rows = await context.Set<Models.Album>()
            .Include(a => a.ArtistRef)
            .AsNoTracking()
            .Select(a => new { a.ArtistId, ArtistName = a.ArtistRef!.Name })
            .ToListAsync();

        return rows
            .GroupBy(r => r.ArtistId)
            .Select(g => new SubsonicArtist(g.Key.ToString(), g.First().ArtistName, g.Count()))
            .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<(SubsonicArtist Artist, IReadOnlyList<SubsonicAlbumSummary> Albums)?> GetArtistAsync(
        string artistId)
    {
        if (!ArtistId.TryParse(artistId, out var id))
        {
            return null;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();

        var artist = await context.Set<Models.Artist>().AsNoTracking().FirstOrDefaultAsync(a => a.Id == id);
        if (artist is null)
        {
            return null;
        }

        var albums = await AlbumsWithIncludes(scope).Where(a => a.ArtistId == id).ToListAsync();
        var summaries = albums
            .OrderByDescending(a => a.Year)
            .Select(a =>
            {
                a.Artist = artist.Name;
                return MapSummary(a);
            })
            .ToList();

        return (new SubsonicArtist(artist.Id.ToString(), artist.Name, summaries.Count), summaries);
    }

    public async Task<IReadOnlyList<SubsonicGenre>> GetGenresAsync()
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var albums = await LoadAlbumsAsync(scope);

        return albums
            .SelectMany(a => a.Genres.Select(g => (Genre: g, a.Tracks.Count)))
            .GroupBy(x => x.Genre, StringComparer.OrdinalIgnoreCase)
            .Select(g => new SubsonicGenre(g.Key, g.Sum(x => x.Count), g.Count()))
            .OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<IReadOnlyList<SubsonicSong>> GetSongsByGenreAsync(string genre, int count, int offset)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var albums = await LoadAlbumsAsync(scope);

        return albums
            .Where(a => a.Genres.Contains(genre, StringComparer.OrdinalIgnoreCase))
            .SelectMany(album => album.OrderedTracks.Cast<Models.AlbumTrack>().Select(t => MapSong(t, album)))
            .Skip(offset)
            .Take(count)
            .ToList();
    }

    public async Task<string?> GetCoverArtPathAsync(string id)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();

        Models.Album? album = null;
        if (AlbumId.TryParse(id, out var albumId))
        {
            album = await context.Set<Models.Album>().AsNoTracking().FirstOrDefaultAsync(a => a.Id == albumId);
        }
        else if (TrackId.TryParse(id, out var trackId))
        {
            album = await context.Set<Models.Album>().AsNoTracking()
                .FirstOrDefaultAsync(a => a.Tracks.Any(t => t.Id == trackId));
        }
        else if (ArtistId.TryParse(id, out var artistId))
        {
            // Use the artist's earliest album that actually has artwork on disk.
            var candidates = await context.Set<Models.Album>().AsNoTracking()
                .Where(a => a.ArtistId == artistId)
                .OrderBy(a => a.Year)
                .ToListAsync();
            return candidates.Select(ArtworkPathFor).FirstOrDefault(p => p is not null);
        }

        return album is null ? null : ArtworkPathFor(album);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────

    private static IQueryable<Models.Album> AlbumsWithIncludes(AsyncServiceScope scope)
    {
        return scope.ServiceProvider.GetRequiredService<AlbumContext>()
            .Set<Models.Album>()
            .Include(a => a.Tracks)
            .Include(a => a.ArtistRef)
            .AsNoTracking();
    }

    private static async Task<List<Models.Album>> LoadAlbumsAsync(AsyncServiceScope scope)
    {
        var albums = await AlbumsWithIncludes(scope).ToListAsync();
        albums.ForEach(HydrateArtist);
        return albums;
    }

    // Album.Artist is [NotMapped] and lives on the ArtistRef FK, so copy it across before mapping.
    private static void HydrateArtist(Models.Album album)
    {
        album.Artist = album.ArtistRef?.Name ?? string.Empty;
    }

    private static IEnumerable<Models.Album> OrderByYear(List<Models.Album> albums, int? fromYear, int? toYear)
    {
        var filtered = albums.Where(a =>
            (fromYear is null || a.Year >= Math.Min(fromYear.Value, toYear ?? fromYear.Value)) &&
            (toYear is null || a.Year <= Math.Max(fromYear ?? toYear.Value, toYear.Value)));

        // Subsonic: fromYear > toYear means descending.
        return fromYear is not null && toYear is not null && fromYear > toYear
            ? filtered.OrderByDescending(a => a.Year)
            : filtered.OrderBy(a => a.Year);
    }

    private string? ArtworkPathFor(Models.Album album)
    {
        var pool = mediaPoolService.GetById(album.MediaPoolId);
        if (pool is null)
        {
            return null;
        }

        var path = FileTypes.GetArtworkStorePath(pool.RootPath, album.Id);
        return File.Exists(path) ? path : null;
    }

    private SubsonicAlbumSummary MapSummary(Models.Album album)
    {
        return new SubsonicAlbumSummary(
            album.Id.ToString(),
            album.Name,
            album.Artist,
            album.ArtistId.ToString(),
            album.Tracks.Count,
            (int)album.Tracks.Sum(t => t.Duration.TotalSeconds),
            album.Year,
            album.DateAdded,
            album.Genres,
            album.MbReleaseGroupId);
    }

    private SubsonicSong MapSong(Models.AlbumTrack track, Models.Album album)
    {
        var path = mediaPoolService.ResolvePath(track);
        long size = 0;
        try
        {
            var info = new FileInfo(path);
            if (info.Exists)
            {
                size = info.Length;
            }
        }
        catch
        {
            // Size is advisory; a missing/inaccessible file just reports 0.
        }

        return new SubsonicSong(
            track.Id.ToString(),
            track.Name,
            album.Artist,
            album.ArtistId.ToString(),
            album.Artist,
            album.Name,
            album.Id.ToString(),
            path,
            album.Year,
            (int)track.Duration.TotalSeconds,
            track.Index,
            track.DiscNumber,
            album.DateAdded,
            album.Genres,
            track.MbRecordingId,
            size);
    }
}
