// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.MediaLibrary;
using Aurena.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Integrations.Library;

// The album plugin's ILibrarySource: maps the album library into the seam's neutral Library* DTOs
// (consumed today by the embedded Subsonic server). Every list/search endpoint pages in the database
// (ORDER BY + LIMIT/OFFSET) rather than loading the whole library per request, so a client syncing a
// large collection in 500-row pages stays O(N) overall instead of O(N^2). Each paged ordering ends in
// a unique tiebreaker (Id) so pages don't overlap or drop rows between requests.
internal class AlbumLibrarySource(IServiceScopeFactory scopeFactory, IMediaPoolService mediaPoolService)
    : ILibrarySource
{
    public SourceId SourceId => AlbumFacetMapper.Source;

    public string DisplayName => "Albums";

    public async Task<IReadOnlyList<LibraryAlbum>> GetAlbumListAsync(
        AlbumSortMode sort, bool descending, int size, int offset, int? fromYear = null, int? toYear = null)
    {
        if (size <= 0)
        {
            return [];
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();

        var query = AlbumsWithIncludes(context);
        if (sort == AlbumSortMode.Year)
        {
            query = ApplyYearRange(query, fromYear, toYear);
        }

        var page = await OrderForPaging(query, sort, descending).Skip(offset).Take(size).ToListAsync();
        page.ForEach(HydrateArtist);
        return page.Select(MapSummary).ToList();
    }

    public async Task<IReadOnlyList<LibraryAlbum>> GetAlbumsByGenreAsync(string genre, int size, int offset)
    {
        if (size <= 0)
        {
            return [];
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();

        var lowered = genre.ToLowerInvariant();
        var page = await (
                from a in AlbumsWithIncludes(context)
                join g in context.Set<Models.AlbumGenre>().AsNoTracking() on a.Id equals g.AlbumId
                where g.Name.ToLower() == lowered
                orderby a.SortName, a.Id
                select a)
            .Skip(offset).Take(size)
            .ToListAsync();

        page.ForEach(HydrateArtist);
        return page.Select(MapSummary).ToList();
    }

    public async Task<IReadOnlyList<LibraryAlbum>> GetRandomAlbumsAsync(int size)
    {
        if (size <= 0)
        {
            return [];
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();

        // Pick ids (cheap), shuffle, then hydrate only the chosen page — random + offset is meaningless,
        // so each call returns a fresh sample.
        var ids = await context.Set<Models.Album>().AsNoTracking().Select(a => a.Id).ToListAsync();
        var picked = ids.OrderBy(_ => Guid.NewGuid()).Take(size).ToList();
        if (picked.Count == 0)
        {
            return [];
        }

        var albums = await AlbumsWithIncludes(context).Where(a => picked.Contains(a.Id)).ToListAsync();
        albums.ForEach(HydrateArtist);
        return albums.Select(MapSummary).ToList();
    }

    public async Task<(LibraryAlbum Album, IReadOnlyList<LibrarySong> Songs)?> GetAlbumAsync(string albumId)
    {
        if (!AlbumId.TryParse(albumId, out var id))
        {
            return null;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();
        var album = await AlbumsWithIncludes(context).FirstOrDefaultAsync(a => a.Id == id);
        if (album is null)
        {
            return null;
        }

        HydrateArtist(album);
        return (MapSummary(album), album.OrderedTracks.Select(t => MapSong((Models.AlbumTrack)t, album)).ToList());
    }

    public async Task<IReadOnlyList<LibrarySong>> SearchSongsAsync(string query, int count, int offset)
    {
        if (count <= 0)
        {
            return [];
        }

        var lower = NormaliseQuery(query);
        var matchAll = lower.Length == 0;
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();

        // Page the tracks table directly (stable order so pages don't overlap), then hydrate the albums
        // those tracks belong to in one follow-up query — there is no track -> album navigation to Include.
        var tracks = await context.Set<Models.AlbumTrack>().AsNoTracking()
            .Where(t => matchAll || t.Name.ToLower().Contains(lower))
            .OrderBy(t => t.AlbumId).ThenBy(t => t.DiscNumber).ThenBy(t => t.Index).ThenBy(t => t.Id)
            .Skip(offset).Take(count)
            .ToListAsync();

        return await MapTracksWithAlbumsAsync(context, tracks);
    }

    public async Task<IReadOnlyList<LibraryAlbum>> SearchAlbumsAsync(string query, int count, int offset)
    {
        if (count <= 0)
        {
            return [];
        }

        var lower = NormaliseQuery(query);
        var matchAll = lower.Length == 0;
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();

        // Match on the mapped ArtistRef.Name, not the [NotMapped] Album.Artist.
        var page = await AlbumsWithIncludes(context)
            .Where(a => matchAll
                        || a.Name.ToLower().Contains(lower)
                        || a.ArtistRef!.Name.ToLower().Contains(lower))
            .OrderBy(a => a.SortName).ThenBy(a => a.Id)
            .Skip(offset).Take(count)
            .ToListAsync();

        page.ForEach(HydrateArtist);
        return page.Select(MapSummary).ToList();
    }

    public async Task<IReadOnlyList<LibraryArtist>> SearchArtistsAsync(string query, int count, int offset)
    {
        if (count <= 0)
        {
            return [];
        }

        var lower = NormaliseQuery(query);
        var matchAll = lower.Length == 0;
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();

        var rows = await context.Set<Models.Artist>().AsNoTracking()
            .Where(ar => context.Set<Models.Album>().Any(al => al.ArtistId == ar.Id))
            .Where(ar => matchAll || ar.Name.ToLower().Contains(lower))
            .OrderBy(ar => ar.SortName).ThenBy(ar => ar.Id)
            .Skip(offset).Take(count)
            .Select(ar => new
            {
                ar.Id,
                ar.Name,
                AlbumCount = context.Set<Models.Album>().Count(al => al.ArtistId == ar.Id)
            })
            .ToListAsync();

        return rows.Select(r => new LibraryArtist(r.Id.ToString(), r.Name, r.AlbumCount)).ToList();
    }

    public async Task<LibrarySong?> GetSongAsync(string songId)
    {
        if (!TrackId.TryParse(songId, out var trackId))
        {
            return null;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();
        var album = await AlbumsWithIncludes(context).FirstOrDefaultAsync(a => a.Tracks.Any(t => t.Id == trackId));
        var track = album?.Tracks.FirstOrDefault(t => t.Id == trackId);
        if (album is null || track is null)
        {
            return null;
        }

        HydrateArtist(album);
        return MapSong(track, album);
    }

    public async Task<IReadOnlyList<LibraryArtist>> GetArtistsAsync()
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();

        // One GROUP BY over albums: only artists that own albums, each with its album count. ArtistRef
        // carries the name (Album.Artist is [NotMapped]).
        var rows = await context.Set<Models.Album>().AsNoTracking()
            .GroupBy(a => new
            {
                a.ArtistId,
                a.ArtistRef!.Name
            })
            .Select(g => new
            {
                g.Key.ArtistId,
                g.Key.Name,
                AlbumCount = g.Count()
            })
            .ToListAsync();

        return rows
            .Select(r => new LibraryArtist(r.ArtistId.ToString(), r.Name, r.AlbumCount))
            .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<(LibraryArtist Artist, IReadOnlyList<LibraryAlbum> Albums)?> GetArtistAsync(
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

        var albums = await AlbumsWithIncludes(context)
            .Where(a => a.ArtistId == id)
            .OrderByDescending(a => a.Year).ThenBy(a => a.SortName)
            .ToListAsync();
        var summaries = albums.Select(a =>
        {
            a.Artist = artist.Name;
            return MapSummary(a);
        }).ToList();

        return (new LibraryArtist(artist.Id.ToString(), artist.Name, summaries.Count), summaries);
    }

    public async Task<IReadOnlyList<LibraryGenre>> GetGenresAsync()
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();

        // Group on a lowercased name so casing variants collapse (matching the old OrdinalIgnoreCase
        // behaviour); Min(Name) keeps a stable display casing. Album and song counts are two simple
        // grouped queries merged by the lowercase key.
        var albumCounts = await context.Set<Models.AlbumGenre>().AsNoTracking()
            .GroupBy(g => g.Name.ToLower())
            .Select(g => new
            {
                g.Key,
                Display = g.Min(x => x.Name)!,
                AlbumCount = g.Count()
            })
            .ToListAsync();

        var songCounts = await (
                from g in context.Set<Models.AlbumGenre>().AsNoTracking()
                join t in context.Set<Models.AlbumTrack>().AsNoTracking() on g.AlbumId equals t.AlbumId
                group t by g.Name.ToLower()
                into grp
                select new
                {
                    grp.Key,
                    SongCount = grp.Count()
                })
            .ToListAsync();
        var songByKey = songCounts.ToDictionary(x => x.Key, x => x.SongCount);

        return albumCounts
            .Select(a => new LibraryGenre(a.Display, songByKey.GetValueOrDefault(a.Key), a.AlbumCount))
            .OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<IReadOnlyList<LibrarySong>> GetSongsByGenreAsync(string genre, int count, int offset)
    {
        if (count <= 0)
        {
            return [];
        }

        var lowered = genre.ToLowerInvariant();
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();

        // Join the genre index to the tracks of its albums and page in the database.
        var tracks = await (
                from t in context.Set<Models.AlbumTrack>().AsNoTracking()
                join g in context.Set<Models.AlbumGenre>().AsNoTracking() on t.AlbumId equals g.AlbumId
                where g.Name.ToLower() == lowered
                orderby t.AlbumId, t.DiscNumber, t.Index, t.Id
                select t)
            .Skip(offset).Take(count)
            .ToListAsync();

        return await MapTracksWithAlbumsAsync(context, tracks);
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

    private static IQueryable<Models.Album> AlbumsWithIncludes(AlbumContext context)
    {
        return context.Set<Models.Album>()
            .Include(a => a.Tracks)
            .Include(a => a.ArtistRef)
            .AsNoTracking();
    }

    // Year-range filter for the year list. Direction is applied separately by OrderForPaging; if both
    // bounds are given they are normalised low..high regardless of order.
    private static IQueryable<Models.Album> ApplyYearRange(
        IQueryable<Models.Album> query, int? fromYear, int? toYear)
    {
        if (fromYear is not null && toYear is not null)
        {
            var lo = (uint)Math.Min(fromYear.Value, toYear.Value);
            var hi = (uint)Math.Max(fromYear.Value, toYear.Value);
            return query.Where(a => a.Year >= lo && a.Year <= hi);
        }

        if (fromYear is not null)
        {
            var lo = (uint)fromYear.Value;
            return query.Where(a => a.Year >= lo);
        }

        if (toYear is not null)
        {
            var hi = (uint)toYear.Value;
            return query.Where(a => a.Year <= hi);
        }

        return query;
    }

    // Orders by the shared AlbumSortMode vocabulary, ending every ordering in the unique Id tiebreaker so
    // pages don't overlap or drop rows between requests.
    private static IQueryable<Models.Album> OrderForPaging(
        IQueryable<Models.Album> query, AlbumSortMode sort, bool descending)
    {
        return sort switch
        {
            AlbumSortMode.Artist => descending
                ? query.OrderByDescending(a => a.ArtistRef!.SortName).ThenByDescending(a => a.SortName)
                    .ThenBy(a => a.Id)
                : query.OrderBy(a => a.ArtistRef!.SortName).ThenBy(a => a.SortName).ThenBy(a => a.Id),
            AlbumSortMode.Year => descending
                ? query.OrderByDescending(a => a.Year).ThenBy(a => a.Id)
                : query.OrderBy(a => a.Year).ThenBy(a => a.Id),
            AlbumSortMode.DateAdded => descending
                ? query.OrderByDescending(a => a.DateAdded).ThenBy(a => a.Id)
                : query.OrderBy(a => a.DateAdded).ThenBy(a => a.Id),
            _ => descending
                ? query.OrderByDescending(a => a.SortName).ThenBy(a => a.Id)
                : query.OrderBy(a => a.SortName).ThenBy(a => a.Id)
        };
    }

    private async Task<List<LibrarySong>> MapTracksWithAlbumsAsync(
        AlbumContext context, List<Models.AlbumTrack> tracks)
    {
        if (tracks.Count == 0)
        {
            return [];
        }

        var albumIds = tracks.Select(t => t.AlbumId).Distinct().ToList();
        var albums = await context.Set<Models.Album>()
            .Include(a => a.ArtistRef)
            .AsNoTracking()
            .Where(a => albumIds.Contains(a.Id))
            .ToListAsync();
        albums.ForEach(HydrateArtist);
        var albumById = albums.ToDictionary(a => a.Id);

        return tracks
            .Where(t => albumById.ContainsKey(t.AlbumId))
            .Select(t => MapSong(t, albumById[t.AlbumId]))
            .ToList();
    }

    // Album.Artist is [NotMapped] and lives on the ArtistRef FK, so copy it across before mapping.
    private static void HydrateArtist(Models.Album album)
    {
        album.Artist = album.ArtistRef?.Name ?? string.Empty;
    }

    // Subsonic clients enumerate the whole library by "searching for everything": Symfonium sends
    // query="" (literally two double-quote characters, URL-encoded as %22%22), others send an empty
    // string or "*". Strip wrapping quotes/stars and whitespace; an empty result means match-all.
    private static string NormaliseQuery(string query)
        => query.Trim().Trim('"', '*').Trim().ToLowerInvariant();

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

    private LibraryAlbum MapSummary(Models.Album album)
    {
        return new LibraryAlbum(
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

    private LibrarySong MapSong(Models.AlbumTrack track, Models.Album album)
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

        return new LibrarySong(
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