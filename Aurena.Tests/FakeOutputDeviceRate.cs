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
    AudioDeviceRateControl rateControl = AudioDeviceRateControl.SetsRateDirectly,
    string? deviceId = null) : IOutputDeviceRate
{
    public AudioDeviceRateControl RateControl => rateControl;

    public int Rate { get; private set; } = sampleRate;

    /// <summary>
    ///     Which device is reporting that rate. Null by default, matching the platforms that cannot say —
    ///     so a test only opts into device identity when it is the thing being tested.
    /// </summary>
    public string? DeviceId { get; private set; } = deviceId;

    /// <summary>Every rate the device was asked to move to, in order — including the ones it refused.</summary>
    public List<int> Requested { get; } = [];

    public int Restored { get; private set; }

    /// <summary>Raised by <see cref="ReportChange" />, standing in for the platform noticing.</summary>
    public event Action? Changed;

    public int CurrentSampleRate() => Rate;

    public string? CurrentDeviceId() => DeviceId;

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

    /// <summary>Whether the device is refusing sole use, the way one already held by something else does.</summary>
    public bool RefusesExclusiveUse { get; set; }

    /// <summary>Whether this process currently holds the device.</summary>
    public bool HeldExclusively { get; private set; }

    /// <summary>Every take/release in order — true for a granted take, false for a release.</summary>
    public List<bool> ExclusiveUse { get; } = [];

    public bool TryTakeExclusiveUse()
    {
        if (RefusesExclusiveUse)
        {
            ExclusiveUse.Add(false);
            return false;
        }

        HeldExclusively = true;
        ExclusiveUse.Add(true);
        return true;
    }

    public void ReleaseExclusiveUse()
    {
        if (!HeldExclusively)
        {
            return;
        }

        HeldExclusively = false;
        ExclusiveUse.Add(false);
    }

    /// <summary>Move the device the way Audio MIDI Setup would, and tell whoever is listening.</summary>
    public void ReportChange(int newRate)
    {
        Rate = newRate;
        Changed?.Invoke();
    }

    /// <summary>
    ///     Make a different device the platform's default — plugging a monitor back in, or unplugging it —
    ///     and tell whoever is listening. The rate comes with it: a different device rarely runs at the
    ///     same rate as the one it replaced, and conflating the two is the bug this exists to catch.
    /// </summary>
    public void ReportDeviceSwap(string newDeviceId, int newRate)
    {
        DefaultMovesSilently(newDeviceId, newRate);
        Changed?.Invoke();
    }

    /// <summary>
    ///     The same swap on a platform with nothing to notify us with — Windows and Linux, today. Whoever
    ///     is listening hears nothing; the change is only there to be found the next time someone asks.
    /// </summary>
    public void DefaultMovesSilently(string newDeviceId, int newRate)
    {
        DeviceId = newDeviceId;
        Rate = newRate;
    }
}
