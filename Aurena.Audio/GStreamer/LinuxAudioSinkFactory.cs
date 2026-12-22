// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.GStreamer.Native;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;

namespace Aurena.Audio.GStreamer;

// Linux's exclusive path. PulseAudio and PipeWire fix their sink's rate when they start and resample
// everything into it, so choosing the rate the hardware runs at means going around the server and opening
// the ALSA device itself — which, like Windows' exclusive mode, takes the card away from everything else
// using it.
//
// The device string comes from the sound server, which knows which card is behind its default sink; asking
// it is what keeps this pointed at the device the user actually hears. Anything unknown falls back to the
// shared sink rather than guessing at hw:0,0, because guessing wrong plays to the wrong card.
[SupportedOSPlatform("linux")]
internal sealed class LinuxAudioSinkFactory(
    IAlsaDeviceLookup devices,
    ILogger<LinuxAudioSinkFactory> logger) : IAudioSinkFactory
{
    private readonly SharedAudioSinkFactory _shared = new();

    public bool SupportsExclusive => true;

    public GstElement Create(string? deviceName, int exclusiveRate)
    {
        if (exclusiveRate <= 0)
        {
            return _shared.Create(deviceName, 0);
        }

        var alsaDevice = devices.DefaultSinkAlsaDevice();
        if (string.IsNullOrEmpty(alsaDevice))
        {
            logger.LogWarning(
                "ALSA: could not tell which card the default sink uses — staying on the shared sink");
            return _shared.Create(deviceName, 0);
        }

        var sink = GstElement.Make(GStreamerNames.Factories.AlsaSink, GStreamerNames.Elements.Sink);
        if (sink is null)
        {
            logger.LogWarning("ALSA: no alsasink in this GStreamer build — staying on the shared sink");
            return _shared.Create(deviceName, 0);
        }

        sink.SetText(GStreamerNames.Properties.Device, alsaDevice);
        logger.LogInformation("ALSA: opening {Device} directly at {Rate} Hz", alsaDevice, exclusiveRate);
        return sink;
    }
}

/// <summary>Which ALSA device sits behind the sound server's default sink, as "hw:0,0".</summary>
internal interface IAlsaDeviceLookup
{
    string? DefaultSinkAlsaDevice();
}
