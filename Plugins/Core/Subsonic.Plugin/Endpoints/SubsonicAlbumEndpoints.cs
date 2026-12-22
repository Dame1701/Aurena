// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MediaLibrary;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using static Subsonic.Plugin.SubsonicFormat;
using static Subsonic.Plugin.SubsonicMappers;
using static Subsonic.Plugin.SubsonicResponseWriter;

namespace Subsonic.Plugin;

// Album / song retrieval: the various list flavours plus single-album and single-song lookups.
internal static class SubsonicAlbumEndpoints
{
    public static void Map(WebApplication app)
    {
        SubsonicEndpoints.MapTwin(app, "getAlbumList", GetAlbumListAsync);
        SubsonicEndpoints.MapTwin(app, "getAlbumList2", GetAlbumList2Async);
        SubsonicEndpoints.MapTwin(app, "getAlbum", GetAlbumAsync);
        SubsonicEndpoints.MapTwin(app, "getSong", GetSongAsync);
    }

    private static async Task GetAlbumListAsync(HttpContext ctx)
    {
        var albums = await QueryAlbumListAsync(ctx);
        await WriteSubsonicAsync(ctx, Ok() with
        {
            AlbumList = new SubsonicAlbumList(albums)
        });
    }

    private static async Task GetAlbumList2Async(HttpContext ctx)
    {
        var albums = await QueryAlbumListAsync(ctx);
        await WriteSubsonicAsync(ctx, Ok() with
        {
            AlbumList2 = new SubsonicAlbumList2(albums)
        });
    }

    private static async Task<SubsonicAlbumDto[]> QueryAlbumListAsync(HttpContext ctx)
    {
        var q = ctx.Request.Query;
        var type = q["type"].FirstOrDefault() ?? "alphabeticalByName";
        var size = ParseInt(q["size"], 500);
        var offset = ParseInt(q["offset"], 0);
        var genre = q["genre"].FirstOrDefault();
        int? fromYear = int.TryParse(q["fromYear"], out var fy) ? fy : null;
        int? toYear = int.TryParse(q["toYear"], out var ty) ? ty : null;

        var library = ctx.ScopedLibrary();

        // The Subsonic ordering vocabulary is translated to the neutral library seam here — byGenre and
        // random are distinct operations (a filter and a sample), not sorts.
        var albums = type switch
        {
            "byGenre" => genre is null
                ? []
                : await library.GetAlbumsByGenreAsync(genre, size, offset),
            "random" => await library.GetRandomAlbumsAsync(size),
            _ => await QuerySortedAsync(library, type, size, offset, fromYear, toYear)
        };

        return albums.Select(MapAlbum).ToArray();
    }

    private static Task<IReadOnlyList<LibraryAlbum>> QuerySortedAsync(
        ILibrarySource library, string type, int size, int offset, int? fromYear, int? toYear)
    {
        var (sort, descending) = type switch
        {
            "alphabeticalByArtist" => (AlbumSortMode.Artist, false),
            "newest" or "recent" => (AlbumSortMode.DateAdded, true),
            // Subsonic convention: fromYear > toYear requests descending.
            "byYear" => (AlbumSortMode.Year, fromYear > toYear),
            _ => (AlbumSortMode.Album, false)
        };

        return library.GetAlbumListAsync(sort, descending, size, offset, fromYear, toYear);
    }

    private static async Task GetAlbumAsync(HttpContext ctx)
    {
        var id = ctx.Request.Query["id"].FirstOrDefault();
        if (id is null)
        {
            await WriteErrorAsync(ctx, 10, "Required parameter id is missing");
            return;
        }

        var result = await ctx.Library().GetAlbumAsync(id);
        if (result is null)
        {
            await WriteErrorAsync(ctx, 70, "Album not found");
            return;
        }

        var (album, songs) = result.Value;
        await WriteSubsonicAsync(ctx, Ok() with
        {
            Album = MapAlbum(album) with
            {
                Song = songs.Select(MapSong).ToArray()
            }
        });
    }

    private static async Task GetSongAsync(HttpContext ctx)
    {
        var id = ctx.Request.Query["id"].FirstOrDefault();
        if (id is null)
        {
            await WriteErrorAsync(ctx, 10, "Required parameter id is missing");
            return;
        }

        var song = await ctx.Library().GetSongAsync(id);
        if (song is null)
        {
            await WriteErrorAsync(ctx, 70, "Song not found");
            return;
        }

        await WriteSubsonicAsync(ctx, Ok() with
        {
            Song = MapSong(song)
        });
    }
}