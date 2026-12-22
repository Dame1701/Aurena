// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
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
// The query shapes live in LibraryQueries and the DTO translation in LibraryMapper; this class opens a
// context per call and joins the two.
internal class AlbumLibrarySource(IServiceScopeFactory scopeFactory, IMediaPoolService mediaPoolService)
    : ILibrarySource
{
    public SourceId SourceId => AlbumFacetMapper.Source;

    public string DisplayName => AlbumsTab.Name;

    public Task<IReadOnlyList<LibraryAlbum>> GetAlbumListAsync(
        AlbumSortMode sort, bool descending, int size, int offset, int? fromYear = null, int? toYear = null)
        => PageOfAlbumsAsync(size, context =>
        {
            var query = LibraryQueries.Albums(context);
            if (sort == AlbumSortMode.Year)
            {
                query = LibraryQueries.ApplyYearRange(query, fromYear, toYear);
            }

            return LibraryQueries.OrderForPaging(query, sort, descending).Skip(offset).Take(size);
        });

    public Task<IReadOnlyList<LibraryAlbum>> GetAlbumsByGenreAsync(string genre, int size, int offset)
    {
        var lowered = genre.ToLowerInvariant();
        return PageOfAlbumsAsync(size, context =>
            (from a in LibraryQueries.Albums(context)
                join g in context.Set<Models.AlbumGenre>().AsNoTracking() on a.Id equals g.AlbumId
                where g.Name.ToLower() == lowered
                orderby a.SortName, a.Id
                select a)
            .Skip(offset).Take(size));
    }

    public Task<IReadOnlyList<LibraryAlbum>> GetRandomAlbumsAsync(int size)
        => size <= 0
            ? EmptyAsync<LibraryAlbum>()
            : WithContextAsync<IReadOnlyList<LibraryAlbum>>(async context =>
            {
                // Pick ids (cheap), shuffle, then hydrate only the chosen page — random + offset is meaningless,
                // so each call returns a fresh sample.
                var ids = await LibraryQueries.Albums(context).Select(a => a.Id).ToListAsync();
                var picked = ids.OrderBy(_ => Guid.NewGuid()).Take(size).ToList();
                if (picked.Count == 0)
                {
                    return [];
                }

                return await SummariesAsync(LibraryQueries.Albums(context).Where(a => picked.Contains(a.Id)));
            });

    public Task<(LibraryAlbum Album, IReadOnlyList<LibrarySong> Songs)?> GetAlbumAsync(string albumId)
        => !AlbumId.TryParse(albumId, out var id)
            ? Task.FromResult<(LibraryAlbum, IReadOnlyList<LibrarySong>)?>(null)
            : WithContextAsync<(LibraryAlbum, IReadOnlyList<LibrarySong>)?>(async context =>
            {
                var album = await LibraryQueries.AlbumsWithTracks(context).FirstOrDefaultAsync(a => a.Id == id);
                if (album is null)
                {
                    return null;
                }

                var songs = album.OrderedTracks.OfType<Models.AlbumTrack>().Select(t => ToSong(t, album)).ToList();
                return (LibraryMapper.ToAlbum(album), songs);
            });

    public Task<IReadOnlyList<LibrarySong>> SearchSongsAsync(string query, int count, int offset)
    {
        var lower = NormaliseQuery(query);
        var matchAll = lower.Length == 0;
        return PageOfSongsAsync(count, context =>
            // Page the tracks table directly (stable order so pages don't overlap); the albums those tracks
            // belong to are hydrated in one follow-up query — there is no track -> album navigation to Include.
            LibraryQueries.Tracks(context)
                .Where(t => matchAll || t.Name.ToLower().Contains(lower))
                .OrderBy(t => t.AlbumId).ThenBy(t => t.DiscNumber).ThenBy(t => t.Index).ThenBy(t => t.Id)
                .Skip(offset).Take(count));
    }

    public Task<IReadOnlyList<LibraryAlbum>> SearchAlbumsAsync(string query, int count, int offset)
    {
        var lower = NormaliseQuery(query);
        var matchAll = lower.Length == 0;
        return PageOfAlbumsAsync(count, context =>
            // Match on the mapped ArtistRef.Name, not the [NotMapped] Album.Artist.
            LibraryQueries.Albums(context)
                .Where(a => matchAll
                            || a.Name.ToLower().Contains(lower)
                            || a.ArtistRef!.Name.ToLower().Contains(lower))
                .OrderBy(a => a.SortName).ThenBy(a => a.Id)
                .Skip(offset).Take(count));
    }

    public Task<IReadOnlyList<LibraryArtist>> SearchArtistsAsync(string query, int count, int offset)
    {
        if (count <= 0)
        {
            return EmptyAsync<LibraryArtist>();
        }

        var lower = NormaliseQuery(query);
        var matchAll = lower.Length == 0;
        return WithContextAsync<IReadOnlyList<LibraryArtist>>(async context =>
        {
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
        });
    }

    public Task<LibrarySong?> GetSongAsync(string songId)
        => !TrackId.TryParse(songId, out var trackId)
            ? Task.FromResult<LibrarySong?>(null)
            : WithContextAsync<LibrarySong?>(async context =>
            {
                var album = await LibraryQueries.AlbumsWithTracks(context)
                    .FirstOrDefaultAsync(a => a.Tracks.Any(t => t.Id == trackId));
                var track = album?.Tracks.FirstOrDefault(t => t.Id == trackId);
                return album is null || track is null ? null : ToSong(track, album);
            });

    public Task<IReadOnlyList<LibraryArtist>> GetArtistsAsync()
        => WithContextAsync<IReadOnlyList<LibraryArtist>>(async context =>
        {
            // One GROUP BY over albums: only artists that own albums, each with its album count. ArtistRef
            // carries the name (Album.Artist is [NotMapped]).
            var rows = await LibraryQueries.Albums(context)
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
        });

    public Task<(LibraryArtist Artist, IReadOnlyList<LibraryAlbum> Albums)?> GetArtistAsync(string artistId)
        => !ArtistId.TryParse(artistId, out var id)
            ? Task.FromResult<(LibraryArtist, IReadOnlyList<LibraryAlbum>)?>(null)
            : WithContextAsync<(LibraryArtist, IReadOnlyList<LibraryAlbum>)?>(async context =>
            {
                var artist = await context.Set<Models.Artist>().AsNoTracking().FirstOrDefaultAsync(a => a.Id == id);
                if (artist is null)
                {
                    return null;
                }

                var albums = await SummariesAsync(LibraryQueries.Albums(context)
                    .Where(a => a.ArtistId == id)
                    .OrderByDescending(a => a.Year).ThenBy(a => a.SortName));

                return (new LibraryArtist(artist.Id.ToString(), artist.Name, albums.Count), albums);
            });

    public Task<IReadOnlyList<LibraryGenre>> GetGenresAsync()
        => WithContextAsync<IReadOnlyList<LibraryGenre>>(async context =>
        {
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
                    join t in LibraryQueries.Tracks(context) on g.AlbumId equals t.AlbumId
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
        });

    public Task<IReadOnlyList<LibrarySong>> GetSongsByGenreAsync(string genre, int count, int offset)
    {
        var lowered = genre.ToLowerInvariant();
        return PageOfSongsAsync(count, context =>
            // Join the genre index to the tracks of its albums and page in the database.
            (from t in LibraryQueries.Tracks(context)
                join g in context.Set<Models.AlbumGenre>().AsNoTracking() on t.AlbumId equals g.AlbumId
                where g.Name.ToLower() == lowered
                orderby t.AlbumId, t.DiscNumber, t.Index, t.Id
                select t)
            .Skip(offset).Take(count));
    }

    public Task<string?> GetCoverArtPathAsync(string id)
        => WithContextAsync(async context =>
        {
            Models.Album? album = null;
            if (AlbumId.TryParse(id, out var albumId))
            {
                album = await LibraryQueries.Albums(context).FirstOrDefaultAsync(a => a.Id == albumId);
            }
            else if (TrackId.TryParse(id, out var trackId))
            {
                album = await LibraryQueries.Albums(context).FirstOrDefaultAsync(a => a.Tracks.Any(t => t.Id == trackId));
            }
            else if (ArtistId.TryParse(id, out var artistId))
            {
                // Use the artist's earliest album that actually has artwork on disk.
                var candidates = await LibraryQueries.Albums(context)
                    .Where(a => a.ArtistId == artistId)
                    .OrderBy(a => a.Year)
                    .ToListAsync();
                return candidates.Select(ArtworkPathFor).FirstOrDefault(p => p is not null);
            }

            return album is null ? null : ArtworkPathFor(album);
        });

    // ── Helpers ──────────────────────────────────────────────────────────────────

    // Every endpoint reads through its own scope and context, so a request never shares state with another.
    private async Task<T> WithContextAsync<T>(Func<AlbumContext, Task<T>> read)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        return await read(scope.ServiceProvider.GetRequiredService<AlbumContext>());
    }

    private static Task<IReadOnlyList<T>> EmptyAsync<T>() => Task.FromResult<IReadOnlyList<T>>([]);

    // A page of album summaries. A non-positive page size asks for nothing, without opening a context.
    private Task<IReadOnlyList<LibraryAlbum>> PageOfAlbumsAsync(
        int size, Func<AlbumContext, IQueryable<Models.Album>> page)
        => size <= 0
            ? EmptyAsync<LibraryAlbum>()
            : WithContextAsync(context => SummariesAsync(page(context)));

    private static async Task<IReadOnlyList<LibraryAlbum>> SummariesAsync(IQueryable<Models.Album> albums)
    {
        var rows = await LibraryQueries.Summarise(albums).ToListAsync();
        return rows.Select(LibraryMapper.ToAlbum).ToList();
    }

    // A page of songs: the tracks come from one paged query, then the albums they belong to are loaded once.
    private Task<IReadOnlyList<LibrarySong>> PageOfSongsAsync(
        int count, Func<AlbumContext, IQueryable<Models.AlbumTrack>> page)
        => count <= 0
            ? EmptyAsync<LibrarySong>()
            : WithContextAsync<IReadOnlyList<LibrarySong>>(async context =>
                await SongsWithAlbumsAsync(context, await page(context).ToListAsync()));

    private async Task<List<LibrarySong>> SongsWithAlbumsAsync(AlbumContext context, List<Models.AlbumTrack> tracks)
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
        var albumById = albums.ToDictionary(a => a.Id);

        return tracks
            .Where(t => albumById.ContainsKey(t.AlbumId))
            .Select(t => ToSong(t, albumById[t.AlbumId]))
            .ToList();
    }

    // An empty query means match-all: the way a client enumerates the library through paged calls.
    private static string NormaliseQuery(string query) => query.Trim().ToLowerInvariant();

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

    // Looks the file up (path and size) once per song; the size is advisory, so a missing or unreadable file
    // reports 0.
    private LibrarySong ToSong(Models.AlbumTrack track, Models.Album album)
    {
        var path = mediaPoolService.ResolvePath(track);
        return LibraryMapper.ToSong(track, album, path, FileLength(path));
    }

    private static long FileLength(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? info.Length : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or NotSupportedException or System.Security.SecurityException)
        {
            return 0;
        }
    }
}
