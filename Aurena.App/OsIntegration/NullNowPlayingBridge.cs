// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Playback;

namespace Aurena.OsIntegration;

// The bridge for an operating system Aurena has nothing to say to — a platform whose back-end isn't written,
// or one with no now-playing surface at all. Reports None so the settings section explains itself rather than
// offering switches that do nothing, and swallows every push. Mirrors NullOutputDeviceRate / NullShareMounter.
internal sealed class NullNowPlayingBridge : INowPlayingBridge
{
    public NowPlayingCapabilities Capabilities => NowPlayingCapabilities.None;

    // Never raised — there is no surface to press a button on. Declared to satisfy the interface; the
    // compiler warning for an event that is never raised is what the pragma below silences.
#pragma warning disable CS0067
    public event EventHandler<NowPlayingCommand>? CommandReceived;
#pragma warning restore CS0067

    public void Enable(bool acceptCommands)
    {
    }

    public void Disable()
    {
    }

    public void SetTrack(NowPlayingTrack? track)
    {
    }

    public void SetPlaybackState(PlayerState state)
    {
    }

    public void SetPositionAnchor(TimeSpan elapsed, TimeSpan duration, bool isPlaying)
    {
    }

    public void SetVolume(float? volume, bool isMuted)
    {
    }
}
