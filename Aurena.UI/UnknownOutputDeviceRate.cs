// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace Aurena.UI;

// The device rate for a view-model with no running audio stack behind it — the Avalonia designer. Reporting
// 0 is what every caller already handles as "this platform cannot say", so the design-time surface shows the
// same thing a Linux or Windows build does today rather than a rate nothing measured.
internal sealed class UnknownOutputDeviceRate : IOutputDeviceRate
{
    // Never notified, so never raised. The compiler is told as much rather than warned about it.
    public event Action? Changed
    {
        add { }
        remove { }
    }

    public AudioDeviceRateControl RateControl => AudioDeviceRateControl.None;

    public int CurrentSampleRate() => 0;

    // Nothing behind the designer to have a default device, let alone one that changes.
    public string? CurrentDeviceId() => null;

    public IReadOnlyList<int> SupportedSampleRates() => [];

    public bool TrySetSampleRate(int sampleRate) => false;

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
