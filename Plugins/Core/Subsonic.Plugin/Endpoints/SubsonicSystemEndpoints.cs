// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using static Subsonic.Plugin.SubsonicResponseWriter;

namespace Subsonic.Plugin;

// System / capability endpoints: liveness, license, who-am-I, folder layout and the scan-status handshake
// clients gate sync on.
internal static class SubsonicSystemEndpoints
{
    // OpenSubsonic extensions Aurena advertises via getOpenSubsonicExtensions. apiKeyAuthentication lets
    // a client authenticate with a single key; transcodeOffset is harmless to claim (we never transcode).
    private static readonly SubsonicOpenExtension[] OpenExtensions =
    [
        new("apiKeyAuthentication", [1]),
        new("transcodeOffset", [1])
    ];

    public static void Map(WebApplication app)
    {
        SubsonicEndpoints.MapTwin(app, "ping", WriteOkAsync);
        SubsonicEndpoints.MapTwin(app, "getLicense", GetLicenseAsync);
        SubsonicEndpoints.MapTwin(app, "getOpenSubsonicExtensions", GetOpenSubsonicExtensionsAsync);
        SubsonicEndpoints.MapTwin(app, "getUser", GetUserAsync);
        SubsonicEndpoints.MapTwin(app, "getMusicFolders", GetMusicFoldersAsync);
        SubsonicEndpoints.MapTwin(app, "getScanStatus", GetScanStatusAsync);
        SubsonicEndpoints.MapTwin(app, "startScan", GetScanStatusAsync);
    }

    private static Task GetLicenseAsync(HttpContext ctx)
        => WriteSubsonicAsync(ctx, Ok() with
        {
            License = new SubsonicLicense(true, ctx.Settings().Username)
        });

    private static Task GetOpenSubsonicExtensionsAsync(HttpContext ctx)
        => WriteSubsonicAsync(ctx, Ok() with
        {
            OpenSubsonicExtensions = OpenExtensions
        });

    private static Task GetUserAsync(HttpContext ctx)
        => WriteSubsonicAsync(ctx, Ok() with
        {
            User = new SubsonicUser
            {
                Username = ctx.Settings().Username
            }
        });

    // One music folder per loaded library source (Albums, Retro, …) so a client can browse or page each as
    // its own library; browse endpoints honour the returned ids via musicFolderId.
    private static Task GetMusicFoldersAsync(HttpContext ctx)
        => WriteSubsonicAsync(ctx, Ok() with
        {
            MusicFolders = new SubsonicMusicFolders(
                ctx.Library().Folders.Select(f => new SubsonicMusicFolder(f.Id, f.Name)).ToArray())
        });

    // The library is always current (Aurena scans it itself), so report a finished, non-scanning state.
    // Clients that gate sync on this then proceed to browse.
    private static Task GetScanStatusAsync(HttpContext ctx)
        => WriteSubsonicAsync(ctx, Ok() with
        {
            ScanStatus = new SubsonicScanStatus(false, null)
        });
}