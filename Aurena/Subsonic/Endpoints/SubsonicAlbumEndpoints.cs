// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using static Aurena.Subsonic.SubsonicFormat;
using static Aurena.Subsonic.SubsonicMappers;
using static Aurena.Subsonic.SubsonicResponseWriter;

namespace Aurena.Subsonic;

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
        await WriteSubsonicAsync(ctx, Ok() with { AlbumList = new SubsonicAlbumList(albums) });
    }

    private static async Task GetAlbumList2Async(HttpContext ctx)
    {
        var albums = await QueryAlbumListAsync(ctx);
        await WriteSubsonicAsync(ctx, Ok() with { AlbumList2 = new SubsonicAlbumList2(albums) });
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

        var albums = await ctx.Library().GetAlbumListAsync(type, size, offset, genre, fromYear, toYear);
        return albums.Select(MapAlbum).ToArray();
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
            Album = MapAlbum(album) with { Song = songs.Select(MapSong).ToArray() }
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

        await WriteSubsonicAsync(ctx, Ok() with { Song = MapSong(song) });
    }
}
