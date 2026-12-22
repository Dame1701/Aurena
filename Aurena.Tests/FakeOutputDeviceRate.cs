// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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

    /// <summary>
    ///     How many bits the device is carrying. 0 — the default — is a device that cannot say, which is
    ///     every platform but macOS today and therefore the behaviour a caller must cope with unprompted.
    /// </summary>
    public int Width { get; set; }

    /// <summary>The widest format the device has, 0 for no ceiling. A 16-bit-only converter sets this.</summary>
    public int MaximumWidth { get; set; }

    /// <summary>
    ///     The narrowest it has, 0 for no floor. A converter that only runs at 32 bits sets this, and is
    ///     the case where the device ends up wider than it was asked for.
    /// </summary>
    public int MinimumWidth { get; set; }

    /// <summary>Every width the device was asked to carry, in order — including the ones it could not.</summary>
    public List<int> WidthRequested { get; } = [];

    public int CurrentSampleWidth() => Width;

    public bool TrySetSampleWidth(int significantBits)
    {
        WidthRequested.Add(significantBits);
        if (Width == 0)
        {
            return false; // a device that cannot report a width cannot be given one either
        }

        Width = significantBits;
        if (MaximumWidth > 0 && Width > MaximumWidth)
        {
            Width = MaximumWidth;
        }

        if (MinimumWidth > 0 && Width < MinimumWidth)
        {
            Width = MinimumWidth;
        }

        return Width >= significantBits;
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

        // Taking the device is the moment the platform chooses which one to hold, so it is also the moment
        // a device that arrived behind the last hold becomes visible — see ReportDeviceArrivedWhileHeld.
        if (_arrivedWhileHeld is not null)
        {
            DeviceId = _arrivedWhileHeld;
            Rate = _rateOfTheArrival;
            _arrivedWhileHeld = null;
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

    private string? _arrivedWhileHeld;
    private int _rateOfTheArrival;

    /// <summary>
    ///     A device the machine has made its default while Aurena holds another one — plugging a monitor
    ///     in mid-track. Modelled apart from an ordinary swap because that is how macOS behaves: a held
    ///     device answers every "which device" question, so the arrival is invisible until the platform
    ///     re-resolves which device to hold, which it does on the next take.
    /// </summary>
    public void ReportDeviceArrivedWhileHeld(string newDeviceId, int newRate)
    {
        _arrivedWhileHeld = newDeviceId;
        _rateOfTheArrival = newRate;
        Changed?.Invoke();
    }
}
