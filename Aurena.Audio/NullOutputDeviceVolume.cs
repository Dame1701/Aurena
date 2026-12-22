// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace Aurena.Audio;

// The platforms whose device volume is not queried: Windows (IAudioEndpointVolume) and Linux (PulseAudio's
// sink volume) could both answer this, and neither is written yet.
//
// Reporting no control is what keeps their absence honest rather than hopeful. On those platforms
// bit-perfect output reaches the device by opening it exclusively, so the fader is inert there for the same
// underlying reason — and saying "the device offers no volume" is true, if not yet the whole truth.
internal sealed class NullOutputDeviceVolume : IOutputDeviceVolume
{
    // Never notified, so never raised. The compiler is told as much rather than warned about it.
    public event Action? VolumeChanged
    {
        add { }
        remove { }
    }

    public bool HasVolumeControl => false;

    public float? CurrentVolume() => null;

    public bool TrySetVolume(float level) => false;

    public bool? CurrentMute() => null;

    public bool TrySetMute(bool muted) => false;

    // Nothing was ever moved, so there is nothing to remember or put back.
    public float? VolumeBeforeAurena => null;

    public void AdoptVolumeBeforeAurena(float level)
    {
    }

    public void RestoreOriginalVolume()
    {
    }
}
