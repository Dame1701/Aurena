// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.GStreamer;
using Aurena.Audio.GStreamer.Native;
using Aurena.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace Albums.Plugin.Tests;

// Real audio files rendered by GStreamer for the probe tests, and whether GStreamer is there to render them.
internal static class NativeMedia
{
    private static readonly Lazy<bool> IsAvailable = new(() =>
    {
        try
        {
            _ = new GStreamerRuntime(NullLogger<GStreamerRuntime>.Instance);

            // On Windows, GIO starts a scan of every registered application when it first loads, and while that
            // runs a probe's discoverer can stall past its five-second timeout and report nothing. Let it finish
            // once, up front, so the probe tests measure the probe and not GIO's start-up.
            GioApplicationScan.WaitUntilDone();
            return true;
        }
        catch
        {
            return false;
        }
    });

    public static bool Available => IsAvailable.Value;

    // Runs a pipeline ending in a filesink to completion and returns the file it wrote.
    public static string Render(string encoder, string extension, string rawCaps = "audio/x-raw,format=S16LE,rate=44100,channels=2")
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.{extension}");
        var location = path.Replace('\\', '/');
        using var pipeline = GstElement.ParseLaunch(
            $"audiotestsrc num-buffers=40 ! {rawCaps} ! {encoder} ! filesink location=\"{location}\"");
        using var bus = pipeline.GetBus();
        pipeline.SetState(GstState.Playing);
        using var end = bus.TimedPop(TimeSpan.FromSeconds(10), GstMessageType.Eos | GstMessageType.Error);
        pipeline.SetState(GstState.Null);

        return end?.Type == GstMessageType.Eos
            ? path
            : throw new InvalidOperationException($"Rendering {extension} failed: {end?.ParseError() ?? "timed out"}");
    }
}
