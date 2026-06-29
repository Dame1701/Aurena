// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using static Subsonic.Plugin.SubsonicFormat;
using static Subsonic.Plugin.SubsonicMappers;
using static Subsonic.Plugin.SubsonicResponseWriter;

namespace Subsonic.Plugin;

// search2 / search3 — same query against artists, albums and songs, differing only in the result wrapper.
internal static class SubsonicSearchEndpoints
{
    public static void Map(WebApplication app)
    {
        SubsonicEndpoints.MapTwin(app, "search2", Search2Async);
        SubsonicEndpoints.MapTwin(app, "search3", Search3Async);
    }

    private static async Task Search2Async(HttpContext ctx)
    {
        var (artists, albums, songs) = await SearchAsync(ctx);
        await WriteSubsonicAsync(ctx, Ok() with
        {
            SearchResult2 = new SubsonicSearchResult2
            {
                Artist = artists,
                Album = albums,
                Song = songs
            }
        });
    }

    private static async Task Search3Async(HttpContext ctx)
    {
        var (artists, albums, songs) = await SearchAsync(ctx);
        await WriteSubsonicAsync(ctx, Ok() with
        {
            SearchResult3 = new SubsonicSearchResult3
            {
                Artist = artists,
                Album = albums,
                Song = songs
            }
        });
    }

    private static async Task<(SubsonicArtistEntry[] Artists, SubsonicAlbumDto[] Albums, SubsonicSongDto[] Songs)>
        SearchAsync(HttpContext ctx)
    {
        var library = ctx.Library();
        var q = ctx.Request.Query;
        var query = q["query"].FirstOrDefault() ?? string.Empty;

        var artists = await library.SearchArtistsAsync(query,
            ParseInt(q["artistCount"], 20), ParseInt(q["artistOffset"], 0));
        var albums = await library.SearchAlbumsAsync(query,
            ParseInt(q["albumCount"], 20), ParseInt(q["albumOffset"], 0));
        var songs = await library.SearchSongsAsync(query,
            ParseInt(q["songCount"], 20), ParseInt(q["songOffset"], 0));

        return (
            artists.Select(MapArtistEntry).ToArray(),
            albums.Select(MapAlbum).ToArray(),
            songs.Select(MapSong).ToArray());
    }
}