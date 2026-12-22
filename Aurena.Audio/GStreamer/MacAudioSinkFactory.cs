// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.GStreamer.Native;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;

namespace Aurena.Audio.GStreamer;

// macOS's sink, with one thing the shared factory cannot do: open a NAMED device rather than the system's
// default.
//
// That matters only in one situation, and it is the situation exclusive output creates. Taking a device
// under hog mode moves the system's default output off it — nothing else may use it, so macOS stops
// offering it as everyone's default. autoaudiosink then opens whatever is default NOW, which is either a
// different device or nothing at all: observed as gst_osx_audio_ring_buffer_open_device() failing and
// playback going silent the moment exclusive control was switched on.
//
// So when Aurena holds a device, the sink is told which one by id. osxaudiosink's "device" property is the
// CoreAudio AudioDeviceID, the same number MacHeldOutputDevice is holding — this is simply handing the sink
// the answer instead of letting it ask a question that now has the wrong answer.
//
// With nothing held there is no such problem and nothing to gain, so it falls back to autoaudiosink exactly
// as before: the ordinary path keeps the element it has always used, and its fallbacks with it.
[SupportedOSPlatform("macos")]
internal sealed class MacAudioSinkFactory(MacHeldOutputDevice heldDevice, ILogger<MacAudioSinkFactory> logger)
    : IAudioSinkFactory
{
    // The rate is reached by writing the device's own, never by opening it exclusively — see
    // MacOutputDeviceRate. Hog mode is a separate claim on top, not a different way of opening.
    public bool SupportsExclusive => false;

    public GstElement Create(string? deviceName, int exclusiveRate)
    {
        // A named device is the kiosk/Linux-style case and is not something macOS is asked for here; it is
        // honoured the way the shared factory does rather than being silently ignored.
        if (!string.IsNullOrEmpty(deviceName))
        {
            var pulse = GstElement.MakeRequired(GStreamerNames.Factories.PulseSink, GStreamerNames.Elements.Sink);
            pulse.SetText(GStreamerNames.Properties.Device, deviceName);
            return pulse;
        }

        if (heldDevice.Held is var held and not 0
            && GstElement.Make(GStreamerNames.Factories.OsxAudioSink, GStreamerNames.Elements.Sink) is { } osx)
        {
            // The id is an AudioDeviceID (a uint32); the property is a gint. Every real device id is well
            // inside int range, and a value that is not would be a device we could not have hogged.
            osx[GStreamerNames.Properties.Device] = (int)held;
            logger.LogInformation("PCM bridge: pinning the sink to the held output device {Device}", held);
            return osx;
        }

        return GstElement.MakeRequired(GStreamerNames.Factories.AutoAudioSink, GStreamerNames.Elements.Sink);
    }
}
