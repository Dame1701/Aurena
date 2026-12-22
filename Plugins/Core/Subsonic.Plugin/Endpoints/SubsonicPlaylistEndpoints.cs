// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using static Subsonic.Plugin.SubsonicMappers;
using static Subsonic.Plugin.SubsonicResponseWriter;

namespace Subsonic.Plugin;

// Playlist CRUD. Reads resolve song ids back through the library so a playlist renders full song detail;
// ids from another source (or since-deleted tracks) simply drop out.
internal static class SubsonicPlaylistEndpoints
{
    public static void Map(WebApplication app)
    {
        SubsonicEndpoints.MapTwin(app, "getPlaylists", GetPlaylistsAsync);
        SubsonicEndpoints.MapTwin(app, "getPlaylist", GetPlaylistAsync);
        SubsonicEndpoints.MapTwin(app, "createPlaylist", CreatePlaylistAsync);
        SubsonicEndpoints.MapTwin(app, "updatePlaylist", UpdatePlaylistAsync);
        SubsonicEndpoints.MapTwin(app, "deletePlaylist", DeletePlaylistAsync);
    }

    private static async Task GetPlaylistsAsync(HttpContext ctx)
    {
        var list = await ctx.Playlists().GetPlaylistsAsync();
        await WriteSubsonicAsync(ctx, Ok() with
        {
            Playlists = new SubsonicPlaylists(list.Select(MapPlaylistSummary).ToArray())
        });
    }

    private static async Task GetPlaylistAsync(HttpContext ctx)
    {
        var library = ctx.Library();
        var id = ctx.Request.Query["id"].FirstOrDefault();
        if (id is null)
        {
            await WriteErrorAsync(ctx, 10, "Required parameter id is missing");
            return;
        }

        var detail = await ctx.Playlists().GetPlaylistAsync(id);
        if (detail is null)
        {
            await WriteErrorAsync(ctx, 70, "Playlist not found");
            return;
        }

        // Resolve each song id to a full song; ids from a source other than the album library
        // (or since-deleted tracks) simply drop out.
        var entries = new List<SubsonicSongDto>();
        foreach (var songId in detail.SongIds)
        {
            var song = await library.GetSongAsync(songId);
            if (song is not null)
            {
                entries.Add(MapSong(song));
            }
        }

        await WriteSubsonicAsync(ctx, Ok() with
        {
            Playlist = new SubsonicPlaylistDto
            {
                Id = detail.Id,
                Name = detail.Name,
                SongCount = entries.Count,
                Duration = entries.Sum(e => e.Duration),
                Owner = ctx.Settings().Username,
                Entry = entries
            }
        });
    }

    private static async Task CreatePlaylistAsync(HttpContext ctx)
    {
        var name = ctx.Request.Query["name"].FirstOrDefault();
        if (name is null)
        {
            await WriteErrorAsync(ctx, 10, "Required parameter name is missing");
            return;
        }

        var songIds = ctx.Request.Query["songId"].Where(s => s is not null).Select(s => s!).ToList();
        var summary = await ctx.Playlists().CreatePlaylistAsync(ctx.Library().SourceId, name, songIds);
        await WriteSubsonicAsync(ctx, Ok() with
        {
            Playlist = MapPlaylistSummary(summary)
        });
    }

    private static async Task UpdatePlaylistAsync(HttpContext ctx)
    {
        var playlistId = ctx.Request.Query["playlistId"].FirstOrDefault();
        if (playlistId is null)
        {
            await WriteErrorAsync(ctx, 10, "Required parameter playlistId is missing");
            return;
        }

        var songIds = ctx.Request.Query["songIdToAdd"].Where(s => s is not null).Select(s => s!).ToList();
        await ctx.Playlists().UpdatePlaylistAsync(ctx.Library().SourceId, playlistId, songIds);
        await WriteOkAsync(ctx);
    }

    private static async Task DeletePlaylistAsync(HttpContext ctx)
    {
        var id = ctx.Request.Query["id"].FirstOrDefault();
        if (id is null)
        {
            await WriteErrorAsync(ctx, 10, "Required parameter id is missing");
            return;
        }

        await ctx.Playlists().DeletePlaylistAsync(id);
        await WriteOkAsync(ctx);
    }
}