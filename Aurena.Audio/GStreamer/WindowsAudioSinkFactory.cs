// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.GStreamer.Native;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;

namespace Aurena.Audio.GStreamer;

// Windows' exclusive path. WASAPI in shared mode runs the endpoint at the mix format the user chose in the
// Sound panel and resamples everything into it; the only way an application picks the rate the hardware
// runs at is to take the endpoint exclusively, which bypasses the mixer — and silences every other
// application for as long as it is held.
//
// wasapisink ships in the bundle (build-scripts/windows/trim-gstreamer.ps1 keeps 'wasapi'), so this is a
// property set rather than a new dependency. Failure is expected and ordinary — another application may
// already hold the endpoint — and is handled by the caller falling back to the shared sink.
[SupportedOSPlatform("windows")]
internal sealed class WindowsAudioSinkFactory(ILogger<WindowsAudioSinkFactory> logger) : IAudioSinkFactory
{
    private readonly SharedAudioSinkFactory _shared = new();

    public bool SupportsExclusive => true;

    public GstElement Create(string? deviceName, int exclusiveRate)
    {
        if (exclusiveRate <= 0)
        {
            return _shared.Create(deviceName, 0);
        }

        var sink = GstElement.Make(GStreamerNames.Factories.WasapiSink, GStreamerNames.Elements.Sink);
        if (sink is null)
        {
            // A trimmed or unusual GStreamer build. Shared still plays, which is the point of falling back
            // rather than refusing to start.
            logger.LogWarning("WASAPI: no wasapisink in this GStreamer build — staying on the shared sink");
            return _shared.Create(deviceName, 0);
        }

        TrySet(sink, GStreamerNames.Properties.Exclusive, true);
        if (!string.IsNullOrEmpty(deviceName))
        {
            TrySet(sink, GStreamerNames.Properties.Device, deviceName);
        }

        logger.LogInformation("WASAPI: opening the endpoint exclusively at {Rate} Hz", exclusiveRate);
        return sink;
    }

    // Properties differ across wasapisink versions, and a missing one must not stop playback: the sink
    // still works, it is simply not exclusive, which the caller discovers from the rate it ends up at.
    private void TrySet(GstElement sink, string property, object value)
    {
        try
        {
            sink[property] = value;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "WASAPI: wasapisink has no '{Property}' property in this build", property);
        }
    }
}
