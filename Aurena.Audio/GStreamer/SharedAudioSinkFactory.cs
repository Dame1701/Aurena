// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Gst;

namespace Aurena.Audio.GStreamer;

// The ordinary sink, for every platform that does not need to take the device to choose its rate — macOS,
// where the rate is a property write, and anything with no exclusive path at all. A named device goes
// through pulsesink (the Linux/kiosk case that names one); otherwise autoaudiosink picks the platform's own.
internal sealed class SharedAudioSinkFactory : IAudioSinkFactory
{
    public bool SupportsExclusive => false;

    public Element Create(string? deviceName, int exclusiveRate)
    {
        if (!string.IsNullOrEmpty(deviceName))
        {
            var pulse = GStreamerNames.Factories.PulseSink.MakeRequired(GStreamerNames.Elements.Sink);
            pulse[GStreamerNames.Properties.Device] = deviceName;
            return pulse;
        }

        return GStreamerNames.Factories.AutoAudioSink.MakeRequired(GStreamerNames.Elements.Sink);
    }
}
