// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Scrobbling.Plugin.Scrobbling.LastFm;

/// <summary>
///     Aurena's registered Last.fm application credentials. These are <b>client</b> credentials: a desktop
///     app must ship the shared secret to sign its requests, so it is inherently public (any user can read
///     it from the binary) — this is not a leak, it is how the Last.fm API works for desktop clients. The
///     per-user session key (obtained via the auth handshake) is the real secret and is never stored here.
/// </summary>
internal static class LastFmCredentials
{
    public const string ApiKey = "567dcd558d35af9fb19f72a545992a68";
    public const string SharedSecret = "abed1f4b0672a01d32422b2051c48586";

    public const string ApiRoot = "https://ws.audioscrobbler.com/2.0/";
    public const string AuthUrl = "https://www.last.fm/api/auth/";
}