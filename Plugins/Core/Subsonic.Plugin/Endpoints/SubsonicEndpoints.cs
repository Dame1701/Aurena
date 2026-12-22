// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Subsonic.Plugin;

// Wires the Subsonic surface onto the web app by delegating to one module per logical group. The route
// table itself lives in each group; this just composes them and provides the twin-route helper they share.
internal static class SubsonicEndpoints
{
    public static void MapSubsonicEndpoints(this WebApplication app)
    {
        SubsonicSystemEndpoints.Map(app);
        SubsonicBrowsingEndpoints.Map(app);
        SubsonicAlbumEndpoints.Map(app);
        SubsonicGenreEndpoints.Map(app);
        SubsonicSearchEndpoints.Map(app);
        SubsonicLibraryStateEndpoints.Map(app);
        SubsonicMediaEndpoints.Map(app);
        SubsonicPlaylistEndpoints.Map(app);
    }

    // Subsonic clients call either /rest/name or /rest/name.view; map both.
    internal static void MapTwin(WebApplication app, string name, RequestDelegate handler)
    {
        app.Map($"/rest/{name}", handler);
        app.Map($"/rest/{name}.view", handler);
    }
}