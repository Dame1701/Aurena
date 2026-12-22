// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.TypedIds;

namespace Subsonic.Plugin;

// The scrobble decision, pulled out of the endpoint so it can be tested without an HttpContext: whether a
// scrobble request is a completed play worth recording, and the event that represents it.
internal static class SubsonicScrobble
{
    /// <summary>
    ///     Builds the play-scrobbled event for a completed listen, or null when the request is a "now
    ///     playing" notification (<c>submission=false</c>) — Aurena records only the completed play, matching
    ///     the client's own scrobble threshold rather than re-deciding it.
    /// </summary>
    public static RemotePlaybackScrobbledEvent? BuildEvent(
        LibrarySong song, SourceId sourceId, TrackId trackId, string? submission, string? timeMs)
    {
        // Absent submission defaults to true per the Subsonic spec; only an explicit "false" is a skip.
        if (bool.TryParse(submission, out var submitted) && !submitted)
        {
            return null;
        }

        return new RemotePlaybackScrobbledEvent(
            sourceId,
            trackId,
            song.Title,
            song.Artist,
            string.IsNullOrEmpty(song.Album) ? null : song.Album,
            TimeSpan.FromSeconds(song.DurationSeconds),
            ParsePlayedAt(timeMs));
    }

    // Subsonic's optional `time` is Unix milliseconds; default to now when absent or unparseable.
    private static DateTime ParsePlayedAt(string? timeMs)
        => long.TryParse(timeMs, out var ms)
            ? DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime
            : DateTime.UtcNow;
}