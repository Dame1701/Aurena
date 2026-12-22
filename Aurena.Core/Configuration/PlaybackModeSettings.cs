// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;

namespace Aurena.Core.Configuration;

// The last-used play-mode axes, persisted so playback comes up the way it was left. Restored by
// AudioPlayService's constructor and written back whenever an axis changes (see PlaybackModeChangedEvent).
public class PlaybackModeSettings
{
    public const string SectionName = "PlaybackMode";

    /// <summary>The order axis: false plays sequentially, true shuffles.</summary>
    public bool Shuffle { get; set; }

    /// <summary>
    ///     The loop axis. Defaults to <see cref="LoopMode.Off" /> — a fresh install plays the collection
    ///     through once and stops rather than looping.
    /// </summary>
    public LoopMode Loop { get; set; } = LoopMode.Off;
}