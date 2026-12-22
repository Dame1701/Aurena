// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Scrobbling.Plugin.Scrobbling;

/// <summary>
///     The standard scrobble rule shared by ListenBrainz, Last.fm and MusicBrainz: a play counts once it
///     has been listened to for at least half its length or four minutes, whichever comes first — and only
///     for tracks longer than 30 seconds. Pure and static so it can be exhaustively unit-tested.
/// </summary>
internal static class ScrobbleEligibility
{
    /// <summary>Tracks at or below this length are never scrobbled (jingles, stingers, gapless fragments).</summary>
    public static readonly TimeSpan MinimumTrackLength = TimeSpan.FromSeconds(30);

    /// <summary>
    ///     The upper bound on the threshold, and the sole threshold for tracks of unknown length — a chiptune
    ///     that loops forever or reports no duration counts once it has actually been playing this long.
    /// </summary>
    public static readonly TimeSpan MaximumThreshold = TimeSpan.FromMinutes(4);

    /// <summary>The listened time at which <paramref name="duration" /> becomes eligible.</summary>
    public static TimeSpan ThresholdFor(TimeSpan duration)
    {
        var half = TimeSpan.FromTicks(duration.Ticks / 2);
        return half < MaximumThreshold ? half : MaximumThreshold;
    }

    /// <summary>
    ///     True once <paramref name="elapsed" /> has reached the threshold. A track of unknown length
    ///     (<paramref name="duration" /> ≤ 0 — common for looping chiptunes) has no half-way point, so it
    ///     qualifies purely on having been played for <see cref="MaximumThreshold" />; a known-length track
    ///     must clear the 30-second floor and reach the half-or-four-minutes mark.
    /// </summary>
    public static bool IsEligible(TimeSpan elapsed, TimeSpan duration)
        => duration <= TimeSpan.Zero
            ? elapsed >= MaximumThreshold
            : duration > MinimumTrackLength && elapsed >= ThresholdFor(duration);

    /// <summary>Converts the engine's 0–100 position percentage into elapsed time against the real duration.</summary>
    public static TimeSpan ElapsedFrom(float positionPercent, TimeSpan duration)
        => positionPercent <= 0 ? TimeSpan.Zero : TimeSpan.FromTicks((long)(duration.Ticks * (positionPercent / 100.0)));
}