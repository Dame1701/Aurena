// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Configuration;

// User controls for the playback loudness-normalisation stage (applied by GStreamerPcmBridge via
// LoudnessGainCoordinator). Mirrors the other AudioProcessing settings; persisted through
// SettingsPersistenceService and broadcast as LoudnessSettingsChangedEvent. On by default so an
// analysed library is levelled out of the box, with clip-prevention guarding boosted tracks.
public class LoudnessSettings
{
    public const string SectionName = "Loudness";

    /// <summary>Master switch — off restores unity gain (playback is never normalised).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Whether to apply per-track, per-album, or context-chosen (Auto) gain.</summary>
    public LoudnessGainMode Mode { get; set; } = LoudnessGainMode.Auto;

    /// <summary>A fixed dB offset added to every analysed track's gain (ReplayGain pre-amp).</summary>
    public int PreAmpDb { get; set; }

    /// <summary>
    ///     When true, a boost is capped using the stored sample peak so a loud master can't be driven past
    ///     full scale into clipping. Costs a little loudness on peaky, quiet-measured tracks.
    /// </summary>
    public bool PreventClipping { get; set; } = true;

    /// <summary>The gain (dB) applied to un-analysed tracks, which carry no measurement of their own.</summary>
    public int FallbackGainDb { get; set; }
}