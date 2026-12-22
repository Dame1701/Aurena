// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using static Subsonic.Plugin.SubsonicFormat;
using static Subsonic.Plugin.SubsonicMappers;
using static Subsonic.Plugin.SubsonicResponseWriter;

namespace Subsonic.Plugin;

// Per-user library state: favourites, ratings, scrobbles and the now-playing / videos / bookmarks
// endpoints clients poll. Favourites (star/unstar/getStarred), setRating and scrobble are wired; the
// now-playing / videos / bookmarks stubs stay empty (Aurena tracks none of them server-side).
internal static class SubsonicLibraryStateEndpoints
{
    public static void Map(WebApplication app)
    {
        SubsonicEndpoints.MapTwin(app, "getStarred", GetStarredAsync);
        SubsonicEndpoints.MapTwin(app, "getStarred2", GetStarred2Async);
        SubsonicEndpoints.MapTwin(app, "star", StarAsync);
        SubsonicEndpoints.MapTwin(app, "unstar", UnstarAsync);
        SubsonicEndpoints.MapTwin(app, "setRating", SetRatingAsync);
        SubsonicEndpoints.MapTwin(app, "scrobble", ScrobbleAsync);
        // The remote client's own play queue, saved server-side for cross-device resume — separate from
        // Aurena's local "Up Next". DSub calls savePlayQueue on every track change; getPlayQueue restores it.
        SubsonicEndpoints.MapTwin(app, "savePlayQueue", SavePlayQueueAsync);
        SubsonicEndpoints.MapTwin(app, "getPlayQueue", GetPlayQueueAsync);
        SubsonicEndpoints.MapTwin(app, "getNowPlaying", GetNowPlayingAsync);
        SubsonicEndpoints.MapTwin(app, "getVideos", GetVideosAsync);
        SubsonicEndpoints.MapTwin(app, "getBookmarks", GetBookmarksAsync);
    }

    private static async Task GetStarredAsync(HttpContext ctx)
        => await WriteSubsonicAsync(ctx, Ok() with
        {
            Starred = new SubsonicStarred
            {
                Song = await BuildStarredSongsAsync(ctx)
            }
        });

    private static async Task GetStarred2Async(HttpContext ctx)
        => await WriteSubsonicAsync(ctx, Ok() with
        {
            Starred2 = new SubsonicStarred
            {
                Song = await BuildStarredSongsAsync(ctx)
            }
        });

    // The favourited songs, each stamped with when it was favourited ("starred") and its rating if any.
    // Aurena favourites only songs, so the artist/album lists stay empty. A favourite whose track no longer
    // resolves (its source is unloaded or the track was removed) is skipped.
    private static async Task<IReadOnlyList<SubsonicSongDto>> BuildStarredSongsAsync(HttpContext ctx)
    {
        var library = ctx.Library();
        var ratings = ctx.Ratings();
        var songs = new List<SubsonicSongDto>();

        foreach (var favourite in ctx.Favourites().GetFavourites())
        {
            if (await library.GetSongAsync(favourite.TrackId.ToString()) is not { } song)
            {
                continue;
            }

            var rating = ratings.GetRating(favourite.SourceId, favourite.TrackId);
            songs.Add(MapSong(song) with
            {
                Starred = FormatDate(favourite.AddedUtc),
                UserRating = rating > 0 ? rating : null
            });
        }

        return songs;
    }

    private static Task StarAsync(HttpContext ctx) => SetFavouritesAsync(ctx, true);

    private static Task UnstarAsync(HttpContext ctx) => SetFavouritesAsync(ctx, false);

    // Applies (un)favourite to every song id in the request. Like setRating, the favourite targets songs
    // and is stored against the source that actually owns the track — so a retro favourite lands on the
    // retro source and an album favourite on the album source — without this endpoint naming either plugin.
    // albumId/artistId params are ignored: Aurena has no album/artist favourite concept.
    private static async Task SetFavouritesAsync(HttpContext ctx, bool favourite)
    {
        var library = ctx.Library();
        var favourites = ctx.Favourites();

        foreach (var id in ctx.Request.Query["id"].Where(id => !string.IsNullOrEmpty(id)))
        {
            if (TrackId.TryParse(id!, out var trackId)
                && await library.FindOwningSourceAsync(id!) is { } sourceId)
            {
                await favourites.SetFavouriteAsync(sourceId, trackId, favourite);
            }
        }

        await WriteOkAsync(ctx);
    }

    // A phone reported a play. Resolve the song and publish it so play history records the play and (if
    // configured) it scrobbles onward — no longer a silent no-op. A "now playing" ping (submission=false)
    // or an id that no longer resolves is just acknowledged with OK.
    private static async Task ScrobbleAsync(HttpContext ctx)
    {
        var id = ctx.Request.Query["id"].FirstOrDefault();
        if (id is not null
            && TrackId.TryParse(id, out var trackId)
            && await ctx.Library().FindOwningSourceAsync(id) is { } sourceId
            && await ctx.Library().GetSongAsync(id) is { } song
            && SubsonicScrobble.BuildEvent(song, sourceId, trackId,
                ctx.Request.Query["submission"].FirstOrDefault(),
                ctx.Request.Query["time"].FirstOrDefault()) is { } scrobbled)
        {
            ctx.Bus().Publish(scrobbled);
        }

        await WriteOkAsync(ctx);
    }

    private static async Task SetRatingAsync(HttpContext ctx)
    {
        var id = ctx.Request.Query["id"].FirstOrDefault();
        if (id is null || !int.TryParse(ctx.Request.Query["rating"], out var rating))
        {
            await WriteErrorAsync(ctx, 10, "Required parameter is missing");
            return;
        }

        // Subsonic ratings target songs; rate them against the source that actually owns the track, so a
        // retro rating lands on the retro source and an album rating on the album source — without this
        // endpoint naming either plugin.
        if (TrackId.TryParse(id, out var trackId)
            && await ctx.Library().FindOwningSourceAsync(id) is { } sourceId)
        {
            await ctx.Ratings().SetRatingAsync(sourceId, trackId, rating);
        }

        await WriteOkAsync(ctx);
    }

    // Persists the client's current queue (ordered song ids), the playing song and position, keyed by the
    // Subsonic user. No ids means "clear my queue" — stored as an empty queue. Aurena's own playback is
    // untouched; this is purely the remote client's resume state.
    private static async Task SavePlayQueueAsync(HttpContext ctx)
    {
        var ids = ctx.Request.Query["id"].Where(id => !string.IsNullOrEmpty(id)).ToArray();
        long.TryParse(ctx.Request.Query["position"].FirstOrDefault(), out var position);

        await ctx.RemotePlayQueue().SaveAsync(new RemotePlayQueue
        {
            Username = ctx.Request.Query["u"].FirstOrDefault() ?? string.Empty,
            TrackIds = string.Join('\n', ids!),
            CurrentTrackId = ctx.Request.Query["current"].FirstOrDefault(),
            PositionMs = position,
            ChangedBy = ctx.Request.Query["c"].FirstOrDefault() ?? string.Empty,
            ChangedUtc = DateTime.UtcNow
        });

        await WriteOkAsync(ctx);
    }

    // Returns the user's saved queue, resolving each stored song id to a full song. A user who has never saved
    // one (or saved an empty queue) gets a bare OK — the valid "nothing to restore" response.
    private static async Task GetPlayQueueAsync(HttpContext ctx)
    {
        var username = ctx.Request.Query["u"].FirstOrDefault() ?? string.Empty;
        var saved = await ctx.RemotePlayQueue().LoadAsync(username);
        if (saved is null || string.IsNullOrEmpty(saved.TrackIds))
        {
            await WriteOkAsync(ctx);
            return;
        }

        var library = ctx.Library();
        var entries = new List<SubsonicSongDto>();
        foreach (var songId in saved.TrackIds.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (await library.GetSongAsync(songId) is { } song)
            {
                entries.Add(MapSong(song));
            }
        }

        await WriteSubsonicAsync(ctx, Ok() with
        {
            PlayQueue = new SubsonicPlayQueue
            {
                Entry = entries,
                Current = saved.CurrentTrackId,
                Position = saved.PositionMs,
                Username = saved.Username,
                Changed = saved.ChangedUtc.ToString("o"),
                ChangedBy = saved.ChangedBy
            }
        });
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