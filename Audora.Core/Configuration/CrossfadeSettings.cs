// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Core.Configuration;

public class CrossfadeSettings
{
    public const string SectionName = "Crossfade";

    /// <summary>Whether crossfade is enabled.</summary>
    public bool Enabled { get; set; } = false;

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
}