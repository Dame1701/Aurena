// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.GStreamer;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using ElementFactory = Gst.ElementFactory;

namespace Aurena.Tests.Services;

/// <summary>
///     A failure here does not show as a failed assertion. It aborts the test host with a
///     <c>NullReferenceException</c> in <c>GLib.Signal.ClosureDisposedCB</c> on the GLib loop thread. See
///     <see cref="BusMessageWatch" />.
/// </summary>
public sealed class GStreamerPcmBridgeTeardownTests
{
    // Each bridge posts state changes to its bus as it starts and stops. With a GLib signal handler on the
    // bus, 300 cycles aborted the host 10 runs in 10 on Linux.
    private const int Cycles = 300;

    [Fact]
    public void Disposing_bridges_while_their_bus_messages_are_being_delivered_does_not_crash()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        // Arrange
        var disposed = 0;

        // Act
        for (var i = 0; i < Cycles; i++)
        {
            CreateBridge().Dispose();
            disposed++;
        }

        // Assert
        Assert.Equal(Cycles, disposed);
    }

    private static GStreamerPcmBridge CreateBridge()
    {
        var bus = new SyncBus();
        var equaliserController = new GStreamerEqualiserController(
            bus,
            new EqualiserSettings(),
            NullLogger<GStreamerEqualiserController>.Instance);

        return new GStreamerPcmBridge(
            PcmFormat.DefaultBus,
            fixedOutputRate: 0,
            bitPerfect: false,
            new SharedAudioSinkFactory(),
            equaliserController,
            bus,
            NullLogger<GStreamerPcmBridge>.Instance);
    }

    private static bool GStreamerAvailable()
    {
        try
        {
            _ = new GStreamerRuntime(NullLogger<GStreamerRuntime>.Instance);
            return ElementFactory.Make("appsrc", "probe") is not null
                   && ElementFactory.Make("autoaudiosink", "probe-sink") is not null;
        }
        catch
        {
            return false;
        }
    }
}
