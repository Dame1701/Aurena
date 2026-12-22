// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.Playback;
using Aurena.Core.Streaming;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Subsonic.Plugin;

// Per-request access to the singletons bridged into the web app's container (plus the immutable settings
// snapshot the server was built with). Lets every handler stay a free function.
internal static class SubsonicRequest
{
    public static AggregateLibrarySource Library(this HttpContext ctx)
        => ctx.RequestServices.GetRequiredService<AggregateLibrarySource>();

    // The library scoped to the request's musicFolderId: a single source when the client named one,
    // otherwise the merged aggregate. Browse/list endpoints use this so a folder-scoped client pages one
    // source natively; single-item lookups (getSong/getAlbum) stay on the aggregate — ids are global.
    public static ILibrarySource ScopedLibrary(this HttpContext ctx)
        => ctx.Library().ForFolder(ctx.Request.Query["musicFolderId"].FirstOrDefault());

    public static IPlaylistSource Playlists(this HttpContext ctx)
        => ctx.RequestServices.GetRequiredService<IPlaylistSource>();

    public static IRatingService Ratings(this HttpContext ctx)
        => ctx.RequestServices.GetRequiredService<IRatingService>();

    public static IFavouriteService Favourites(this HttpContext ctx)
        => ctx.RequestServices.GetRequiredService<IFavouriteService>();

    public static IRemotePlayQueueStore RemotePlayQueue(this HttpContext ctx)
        => ctx.RequestServices.GetRequiredService<IRemotePlayQueueStore>();

    public static IMemoryMessageBus Bus(this HttpContext ctx)
        => ctx.RequestServices.GetRequiredService<IMemoryMessageBus>();

    public static SubsonicSettings Settings(this HttpContext ctx)
        => ctx.RequestServices.GetRequiredService<SubsonicSettings>();

    // Optional: null when the audio-transformation plugin isn't loaded, in which case streaming can't
    // transcode and falls back to serving the original file.
    public static IStreamTranscoder? Transcoder(this HttpContext ctx)
        => ctx.RequestServices.GetService<IStreamTranscoder>();

    // The transcode cache, registered alongside the transcoder — so it's present exactly when a transcode
    // can happen, which is the only time the stream endpoint reaches for it.
    public static SubsonicTranscodeCache TranscodeCache(this HttpContext ctx)
        => ctx.RequestServices.GetRequiredService<SubsonicTranscodeCache>();

    // The decodable-source providers of the loaded plugins (retro synthesises tunes to PCM). Empty when none
    // is loaded, in which case such a track can't be streamed and is served as-is.
    public static IEnumerable<IDecodableSourceProvider> DecodableSources(this HttpContext ctx)
        => ctx.RequestServices.GetServices<IDecodableSourceProvider>();
}