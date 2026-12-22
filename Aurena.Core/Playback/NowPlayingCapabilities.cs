// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Playback;

/// <summary>
///     What a platform's now-playing surface can actually honour. Reported by
///     <see cref="INowPlayingBridge.Capabilities" /> so a caller offers only what will work rather than
///     switches that silently do nothing — the same reason <see cref="IOutputDeviceRate.SupportedSampleRates" />
///     answers "can this platform drive the device at all" instead of a separate flag.
/// </summary>
[Flags]
public enum NowPlayingCapabilities
{
    /// <summary>Nothing. This platform has no surface Aurena can reach (or its back-end isn't written yet).</summary>
    None = 0,

    /// <summary>Title, collection, artist and artwork can be shown somewhere the OS draws them.</summary>
    NowPlaying = 1,

    /// <summary>
    ///     The OS routes its transport buttons and media keys back to whoever owns the surface, so claiming it
    ///     also claims play/pause/next/previous.
    /// </summary>
    TransportCommands = 2,

    /// <summary>The surface carries a volume control the user can move, and reports where they moved it to.</summary>
    Volume = 4,

    /// <summary>The surface's position bar is draggable, so it can ask for an absolute seek.</summary>
    Seek = 8
}
