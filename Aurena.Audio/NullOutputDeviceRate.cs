// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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

    // No query, so no device to name either. Null is "no information", which is exactly the state
    // these platforms are in — and it keeps the output chain from re-opening over nothing.
    public string? CurrentDeviceId() => null;

    public IReadOnlyList<int> SupportedSampleRates() => [];

    public bool TrySetSampleRate(int sampleRate) => false;

    // Same answer as the rate, for the same reason: no query is written, so the honest report is that the
    // width is unknown rather than that it is fine.
    public int CurrentSampleWidth() => 0;

    public bool TrySetSampleWidth(int significantBits) => false;

    public bool TryTakeExclusiveUse() => false;

    public void ReleaseExclusiveUse()
    {
    }

    // Nothing was ever moved, so there is nothing to put back.
    public void RestoreOriginalRate()
    {
    }
}
