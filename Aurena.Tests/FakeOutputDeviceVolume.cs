// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace Aurena.Tests;

/// <summary>
///     A device whose volume can be read and written, standing in for CoreAudio.
///     <para>
///         Constructed without a control by default, matching a fixed-output DAC and every platform whose
///         query is not written — so a test opts into having one only when that is the thing being tested.
///     </para>
/// </summary>
internal sealed class FakeOutputDeviceVolume(bool hasControl = false, float level = 0.5f) : IOutputDeviceVolume
{
    /// <summary>Where the device is now. Readable by a test as the thing the fader actually moved.</summary>
    public float Level { get; private set; } = level;

    public bool Muted { get; private set; }

    /// <summary>Whether this device has a mute of its own. Some have a volume and no mute.</summary>
    public bool HasMute { get; init; } = true;

    /// <summary>Every level the device was asked for, in order — including any it refused.</summary>
    public List<float> Requested { get; } = [];

    /// <summary>Set to make every write fail, standing in for a device that reports a volume it will not let go.</summary>
    public bool RefusesWrites { get; init; }

    public int RestoreCount { get; private set; }

    public bool HasVolumeControl => hasControl;

    public event Action? VolumeChanged;

    public float? CurrentVolume() => hasControl ? Level : null;

    public bool TrySetVolume(float wanted)
    {
        Requested.Add(wanted);
        if (!hasControl || RefusesWrites)
        {
            return false;
        }

        RememberBeforeAurena();
        Level = Math.Clamp(wanted, 0f, 1f);
        return true;
    }

    public bool? CurrentMute() => hasControl && HasMute ? Muted : null;

    public bool TrySetMute(bool muted)
    {
        if (!hasControl || !HasMute || RefusesWrites)
        {
            return false;
        }

        Muted = muted;
        return true;
    }

    public float? VolumeBeforeAurena { get; private set; }

    public void AdoptVolumeBeforeAurena(float before) => VolumeBeforeAurena ??= before;

    public void RestoreOriginalVolume()
    {
        RestoreCount++;
        if (VolumeBeforeAurena is { } before)
        {
            Level = before;
            VolumeBeforeAurena = null;
        }
    }

    /// <summary>The device's own knob being turned, or another application moving it.</summary>
    public void ReportChange(float newLevel)
    {
        Level = newLevel;
        VolumeChanged?.Invoke();
    }

    // Mirrors the real implementation: the level to give back is read once, before we are the reason it
    // changed, and not again.
    private void RememberBeforeAurena() => VolumeBeforeAurena ??= Level;
}
