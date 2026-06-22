// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.MediaLibrary;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Subsonic;

// Per-request access to the singletons bridged into the web app's container (plus the immutable settings
// snapshot the server was built with). Lets every handler stay a free function.
internal static class SubsonicRequest
{
    public static ILibrarySource Library(this HttpContext ctx)
    {
        return ctx.RequestServices.GetRequiredService<ILibrarySource>();
    }

    public static IPlaylistSource Playlists(this HttpContext ctx)
    {
        return ctx.RequestServices.GetRequiredService<IPlaylistSource>();
    }

    public static IRatingService Ratings(this HttpContext ctx)
    {
        return ctx.RequestServices.GetRequiredService<IRatingService>();
    }

    public static SubsonicSettings Settings(this HttpContext ctx)
    {
        return ctx.RequestServices.GetRequiredService<SubsonicSettings>();
    }
}
