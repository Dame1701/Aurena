// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using static Subsonic.Plugin.SubsonicResponseWriter;

namespace Subsonic.Plugin;

// Per-user library state: favourites, ratings, scrobbles and the now-playing / videos / bookmarks
// endpoints clients poll. Most are stubbed (Aurena tracks none of them server-side) except setRating,
// which Aurena does persist.
internal static class SubsonicLibraryStateEndpoints
{
    public static void Map(WebApplication app)
    {
        SubsonicEndpoints.MapTwin(app, "getStarred", GetStarredAsync);
        SubsonicEndpoints.MapTwin(app, "getStarred2", GetStarred2Async);
        SubsonicEndpoints.MapTwin(app, "star", WriteOkAsync);
        SubsonicEndpoints.MapTwin(app, "unstar", WriteOkAsync);
        SubsonicEndpoints.MapTwin(app, "setRating", SetRatingAsync);
        SubsonicEndpoints.MapTwin(app, "scrobble", WriteOkAsync);
        SubsonicEndpoints.MapTwin(app, "getNowPlaying", GetNowPlayingAsync);
        SubsonicEndpoints.MapTwin(app, "getVideos", GetVideosAsync);
        SubsonicEndpoints.MapTwin(app, "getBookmarks", GetBookmarksAsync);
    }

    private static Task GetStarredAsync(HttpContext ctx)
        => WriteSubsonicAsync(ctx, Ok() with
        {
            Starred = new SubsonicStarred()
        });

    private static Task GetStarred2Async(HttpContext ctx)
        => WriteSubsonicAsync(ctx, Ok() with
        {
            Starred2 = new SubsonicStarred()
        });

    private static async Task SetRatingAsync(HttpContext ctx)
    {
        var id = ctx.Request.Query["id"].FirstOrDefault();
        if (id is null || !int.TryParse(ctx.Request.Query["rating"], out var rating))
        {
            await WriteErrorAsync(ctx, 10, "Required parameter is missing");
            return;
        }

        // Subsonic ratings target songs; rate them against whichever source backs the library, so this
        // stays correct without naming a plugin (the library carries its own SourceId).
        if (TrackId.TryParse(id, out var trackId))
        {
            await ctx.Ratings().SetRatingAsync(ctx.Library().SourceId, trackId, rating);
        }

        await WriteOkAsync(ctx);
    }

    private static Task GetNowPlayingAsync(HttpContext ctx)
        => WriteSubsonicAsync(ctx, Ok() with
        {
            NowPlaying = new SubsonicNowPlaying([])
        });

    private static Task GetVideosAsync(HttpContext ctx)
        => WriteSubsonicAsync(ctx, Ok() with
        {
            Videos = new SubsonicVideos([])
        });

    private static Task GetBookmarksAsync(HttpContext ctx)
        => WriteSubsonicAsync(ctx, Ok() with
        {
            Bookmarks = new SubsonicBookmarks([])
        });
}