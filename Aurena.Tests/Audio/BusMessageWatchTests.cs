// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using Aurena.Audio.GStreamer;
using Microsoft.Extensions.Logging.Abstractions;
using ElementFactory = Gst.ElementFactory;
using GstState = Gst.State;
using Pipeline = Gst.Pipeline;

namespace Aurena.Tests.Audio;

// Reads the GObject reference count straight out of native memory (offset 8 on 64-bit), like
// GstObjectTeardownTests. Environment-gated like the other real-GStreamer tests.
public sealed class BusMessageWatchTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    // A message holds a reference to the element that posted it. If anything keeps a delivered message
    // alive, it keeps that element alive too, and a pipeline kept alive keeps its bus's descriptors.
    [Fact]
    public void A_delivered_message_no_longer_holds_its_source()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        // Arrange
        var pipeline = new Pipeline("watch-test");
        var bus = pipeline.Bus;
        var baseline = ReferenceCount(pipeline.Handle);
        using var delivered = new ManualResetEventSlim();
        using var watch = new BusMessageWatch(bus, _ => delivered.Set());

        // Act
        pipeline.SetState(GstState.Ready);
        var wasDelivered = delivered.Wait(Timeout);
        var remaining = ReferenceCountOnceSettled(pipeline.Handle, baseline);

        // Assert
        Assert.True(wasDelivered, "the pipeline's state change never reached the watch");
        Assert.Equal(baseline, remaining);
        watch.Dispose();
        bus.Release();
        pipeline.Destroy();
    }

    // The watch's callback returns on the GLib loop thread a moment after the handler signals.
    private static int ReferenceCountOnceSettled(IntPtr handle, int expected)
    {
        var deadline = DateTime.UtcNow + Timeout;
        var count = ReferenceCount(handle);
        while (count != expected && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(20);
            count = ReferenceCount(handle);
        }

        return count;
    }

    private static int ReferenceCount(IntPtr handle) => Marshal.ReadInt32(handle, 8);

    private static bool GStreamerAvailable()
    {
        try
        {
            _ = new GStreamerRuntime(NullLogger<GStreamerRuntime>.Instance);
            return ElementFactory.Make("identity", "probe") is not null;
        }
        catch
        {
            return false;
        }
    }
}
