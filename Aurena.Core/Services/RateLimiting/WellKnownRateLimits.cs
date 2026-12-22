// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Services.RateLimiting;

/// <summary>
///     Recommended limiter keys and intervals for the third-party APIs Aurena talks to. Centralised here
///     because several are hit from more than one plugin (MusicBrainz from three places, iTunes from two),
///     and they must all use the same key to share one limiter. Intervals reflect each service's published
///     guidance and are deliberately conservative; tune them in one place if a service changes its policy.
/// </summary>
public static class WellKnownRateLimits
{
    /// <summary>MusicBrainz web service: hard 1 request/second per IP.</summary>
    public static readonly RateLimiterRegistration MusicBrainz =
        new("musicbrainz", TimeSpan.FromMilliseconds(1100));

    /// <summary>AcoustID: 3 requests/second per application key.</summary>
    public static readonly RateLimiterRegistration AcoustId =
        new("acoustid", TimeSpan.FromMilliseconds(350));

    /// <summary>iTunes Search API: ~20 requests/minute; kept modest so bulk artwork scans stay polite.</summary>
    public static readonly RateLimiterRegistration ITunes =
        new("itunes", TimeSpan.FromMilliseconds(1000));

    /// <summary>Deezer API: ~50 requests/5 seconds.</summary>
    public static readonly RateLimiterRegistration Deezer =
        new("deezer", TimeSpan.FromMilliseconds(250));

    /// <summary>Cover Art Archive (Internet Archive backed): no hard cap, asks callers to be gentle.</summary>
    public static readonly RateLimiterRegistration CoverArtArchive =
        new("coverartarchive", TimeSpan.FromMilliseconds(1000));

    /// <summary>Podcast Index API: generous; a light spacing to avoid bursts.</summary>
    public static readonly RateLimiterRegistration PodcastIndex =
        new("podcastindex", TimeSpan.FromMilliseconds(250));

    /// <summary>ListenBrainz submit API: no hard cap, asks clients to be reasonable; ~1 request/second.</summary>
    public static readonly RateLimiterRegistration ListenBrainz =
        new("listenbrainz", TimeSpan.FromMilliseconds(1000));

    /// <summary>Last.fm API: no hard published cap; a light spacing keeps scrobble bursts polite.</summary>
    public static readonly RateLimiterRegistration LastFm =
        new("lastfm", TimeSpan.FromMilliseconds(250));
}