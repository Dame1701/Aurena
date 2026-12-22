// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.Pcm;
using Aurena.Core;

namespace Aurena.Tests;

// The output end of the bridge, with no GStreamer behind it.
internal sealed class FakeOutputControl : IPcmOutputControl
{
    public PcmFormat OutputFormat { get; set; } = PcmFormat.DefaultBus;

    public PcmFormat BusFormat { get; set; } = PcmFormat.DefaultBus;

    public bool EqualiserOversampled { get; set; }

    public event Action? FormatChanged;

    public int PinnedRate { get; private set; }

    /// <summary>Every exclusive-open request, in order; 0 means "let the device go".</summary>
    public List<int> ExclusiveRequests { get; } = [];

    public void SetExclusiveOutput(int sampleRate)
    {
        ExclusiveRequests.Add(sampleRate);
        ExclusiveOutputHeld = sampleRate > 0 && !RefusesExclusiveOutput;
    }

    /// <summary>Whether the sink refuses the exclusive open, the way a device in use does.</summary>
    public bool RefusesExclusiveOutput { get; set; }

    public bool ExclusiveOutputHeld { get; private set; }

    /// <summary>How many times the sink has been asked to re-resolve the platform's default device.</summary>
    public int Reopened { get; private set; }

    public void ReopenOutputDevice() => Reopened++;

    // Mirrors the bridge: pinning a rate is what the device is then fed, and the change is announced
    // as it is applied — which is before anything has touched the hardware.
    /// <summary>Whether the chain was last asked for bit-perfect output.</summary>
    public bool BitPerfect { get; private set; }

    public void ApplyOutputSettings(int fixedOutputRate, bool bitPerfect)
    {
        if (PinnedRate == fixedOutputRate && BitPerfect == bitPerfect)
        {
            return;
        }

        PinnedRate = fixedOutputRate;
        BitPerfect = bitPerfect;
        if (fixedOutputRate > 0)
        {
            OutputFormat = PcmFormat.StereoFloat(fixedOutputRate);
        }

        FormatChanged?.Invoke();
    }

    public void RaiseFormatChanged(PcmFormat format)
    {
        OutputFormat = format;
        FormatChanged?.Invoke();
    }
}
