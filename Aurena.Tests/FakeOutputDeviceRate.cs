// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace Aurena.Tests;

// A stand-in for the audio hardware: it reports a rate, records every request to move it, and can refuse
// them the way a device that does not offer a rate does. Defaults to reporting nothing, which is how the
// platforms without a query behave and therefore what a view-model should cope with unprompted.
internal sealed class FakeOutputDeviceRate(
    int sampleRate = 0,
    bool accepts = true,
    IReadOnlyList<int>? supported = null,
    AudioDeviceRateControl rateControl = AudioDeviceRateControl.SetsRateDirectly) : IOutputDeviceRate
{
    public AudioDeviceRateControl RateControl => rateControl;

    public int Rate { get; private set; } = sampleRate;

    /// <summary>Every rate the device was asked to move to, in order — including the ones it refused.</summary>
    public List<int> Requested { get; } = [];

    public int Restored { get; private set; }

    /// <summary>Raised by <see cref="ReportChange" />, standing in for the platform noticing.</summary>
    public event Action? Changed;

    public int CurrentSampleRate() => Rate;

    // Empty by default, matching a platform that cannot move the device at all.
    public IReadOnlyList<int> SupportedSampleRates() => supported ?? [];

    public bool TrySetSampleRate(int rate)
    {
        Requested.Add(rate);
        if (!accepts)
        {
            return false;
        }

        Rate = rate;
        return true;
    }

    public void RestoreOriginalRate() => Restored++;

    /// <summary>Move the device the way Audio MIDI Setup would, and tell whoever is listening.</summary>
    public void ReportChange(int newRate)
    {
        Rate = newRate;
        Changed?.Invoke();
    }
}
