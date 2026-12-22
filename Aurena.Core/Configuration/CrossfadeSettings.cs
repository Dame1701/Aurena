// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Configuration;

public class CrossfadeSettings
{
    public const string SectionName = "Crossfade";

    /// <summary>Whether crossfade is enabled.</summary>
    public bool Enabled { get; set; }

    /// <summary>
    ///     How many seconds before the current track ends to begin the crossfade.
    ///     The incoming track fades in over the same window.
    /// </summary>
    public int DurationSeconds { get; set; } = 3;

    public void Apply(bool enabled, int durationSeconds)
    {
        Enabled = enabled;
        DurationSeconds = durationSeconds;
    }

    /// <summary>
    ///     Whether a track of the given length is eligible to crossfade. A fade only runs when the
    ///     track is at least twice the fade window long — long enough to play at full level for the
    ///     fade duration before the fade-out begins; shorter tracks advance gaplessly instead.
    ///     The engine gates the start of the fade on this, and the transport gates how much of the
    ///     progress bar it reserves for the fade window on the *same* rule, so the two can never
    ///     disagree — a disagreement made a sub-2×-fade track show a bar shortened for a fade that
    ///     never fired, leaving it stuck at 100% until the track's real end.
    /// </summary>
    public bool WillCrossfade(TimeSpan trackDuration)
        => WillCrossfade(Enabled, DurationSeconds, trackDuration);

    /// <inheritdoc cref="WillCrossfade(TimeSpan)" />
    public static bool WillCrossfade(bool enabled, int durationSeconds, TimeSpan trackDuration)
    {
        if (!enabled)
        {
            return false;
        }

        var window = Math.Max(durationSeconds, 1);
        return trackDuration.TotalSeconds >= window * 2.0;
    }
}