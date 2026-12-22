// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using static Subsonic.Plugin.SubsonicFormat;
using static Subsonic.Plugin.SubsonicMappers;
using static Subsonic.Plugin.SubsonicResponseWriter;

namespace Subsonic.Plugin;

// Genre listing and the songs-within-a-genre browse.
internal static class SubsonicGenreEndpoints
{
    public static void Map(WebApplication app)
    {
        SubsonicEndpoints.MapTwin(app, "getGenres", GetGenresAsync);
        SubsonicEndpoints.MapTwin(app, "getSongsByGenre", GetSongsByGenreAsync);
    }

    private static async Task GetGenresAsync(HttpContext ctx)
    {
        var genres = await ctx.Library().GetGenresAsync();
        await WriteSubsonicAsync(ctx, Ok() with
        {
            Genres = new SubsonicGenres(genres
                .Select(g => new SubsonicGenreDto
                {
                    Value = g.Name,
                    SongCount = g.SongCount,
                    AlbumCount = g.AlbumCount
                })
                .ToArray())
        });
    }

    private static async Task GetSongsByGenreAsync(HttpContext ctx)
    {
        var genre = ctx.Request.Query["genre"].FirstOrDefault();
        if (genre is null)
        {
            await WriteErrorAsync(ctx, 10, "Required parameter genre is missing");
            return;
        }

        var count = ParseInt(ctx.Request.Query["count"], 10);
        var offset = ParseInt(ctx.Request.Query["offset"], 0);
        var songs = await ctx.ScopedLibrary().GetSongsByGenreAsync(genre, count, offset);
        await WriteSubsonicAsync(ctx, Ok() with
        {
            SongsByGenre = new SubsonicSongsByGenre(songs.Select(MapSong).ToArray())
        });
    }
}