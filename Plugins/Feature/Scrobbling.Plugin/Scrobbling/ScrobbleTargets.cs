// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Scrobbling.Plugin.Scrobbling;

/// <summary>
///     The stable identifiers for each scrobble destination. Persisted on every queued listen's
///     <c>Target</c> column and used to match a queued row to the <see cref="IScrobbler" /> that delivers
///     it — so they must never change once rows exist.
/// </summary>
internal static class ScrobbleTargets
{
    public const string ListenBrainz = "listenbrainz";
    public const string LastFm = "lastfm";
}