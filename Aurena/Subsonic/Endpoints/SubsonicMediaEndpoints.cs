// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using static Aurena.Subsonic.SubsonicFormat;

namespace Aurena.Subsonic;

// Binary delivery: streaming/downloading a track file and serving cover art. These bypass the JSON
// envelope and write the file directly.
internal static class SubsonicMediaEndpoints
{
    public static void Map(WebApplication app)
    {
        SubsonicEndpoints.MapTwin(app, "stream", StreamAsync);
        SubsonicEndpoints.MapTwin(app, "download", StreamAsync);
        SubsonicEndpoints.MapTwin(app, "getCoverArt", GetCoverArtAsync);
    }

    private static async Task StreamAsync(HttpContext ctx)
    {
        var id = ctx.Request.Query["id"].FirstOrDefault();
        if (id is null)
        {
            ctx.Response.StatusCode = 400;
            return;
        }

        var song = await ctx.Library().GetSongAsync(id);
        if (song is null || !File.Exists(song.FilePath))
        {
            ctx.Response.StatusCode = 404;
            return;
        }

        ctx.Response.ContentType = ContentTypeFor(Path.GetExtension(song.FilePath));
        ctx.Response.ContentLength = new FileInfo(song.FilePath).Length;
        await ctx.Response.SendFileAsync(song.FilePath, ctx.RequestAborted);
    }

    private static async Task GetCoverArtAsync(HttpContext ctx)
    {
        var id = ctx.Request.Query["id"].FirstOrDefault();
        if (id is null)
        {
            ctx.Response.StatusCode = 400;
            return;
        }

        var path = await ctx.Library().GetCoverArtPathAsync(id);
        if (path is null || !File.Exists(path))
        {
            ctx.Response.StatusCode = 404;
            return;
        }

        ctx.Response.ContentType = ContentTypeFor(Path.GetExtension(path));
        ctx.Response.ContentLength = new FileInfo(path).Length;
        await ctx.Response.SendFileAsync(path, ctx.RequestAborted);
    }
}
