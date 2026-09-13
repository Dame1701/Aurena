// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace Aurena.Audio;

// The platforms whose query is not written yet (Windows: WASAPI's mix format; Linux: PulseAudio or ALSA).
// Reporting 0 is what keeps their absence honest: the transport shows no device stage and "Match device"
// has nothing to match, so it falls back to leaving the output unpinned rather than inventing a rate.
internal sealed class NullOutputDeviceRate : IOutputDeviceRate
{
    // Never notified, so never raised. The compiler is told as much rather than warned about it.
    public event Action? Changed
    {
        add { }
        remove { }
    }

    public AudioDeviceRateControl RateControl => AudioDeviceRateControl.None;

    public int CurrentSampleRate() => 0;

    public IReadOnlyList<int> SupportedSampleRates() => [];

    public bool TrySetSampleRate(int sampleRate) => false;

    // Nothing was ever moved, so there is nothing to put back.
    public void RestoreOriginalRate()
    {
    }
}
