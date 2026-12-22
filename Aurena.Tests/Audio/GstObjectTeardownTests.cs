// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using Aurena.Audio.GStreamer;
using Microsoft.Extensions.Logging.Abstractions;
using ElementFactory = Gst.ElementFactory;
using Pipeline = Gst.Pipeline;

namespace Aurena.Tests.Audio;

// The two gstreamer-sharp bindings hold different numbers of references per wrapper, so these read the
// GObject reference count straight out of native memory (offset 8 on 64-bit) to check that teardown
// releases exactly the reference we were handed. Environment-gated like the other real-GStreamer tests.
public sealed class GstObjectTeardownTests
{
    // A bus is reference-counted by its pipeline too. Releasing ours must leave the pipeline's: one more
    // and the bus leaks its descriptors, one fewer and the pipeline is left pointing at freed memory.
    [Fact]
    public void Releasing_a_bus_leaves_only_the_pipelines_reference()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        // Arrange
        var pipeline = new Pipeline("teardown-test");
        var bus = pipeline.Bus;
        var busHandle = bus.Handle;

        // Act
        bus.Release();

        // Assert
        Assert.Equal(1, ReferenceCount(busHandle));
        pipeline.Destroy();
    }

    // An unparented element is ours alone, so releasing it must free it without touching freed memory.
    // Reaching the end of this test without an access violation is the assertion.
    [Fact]
    public void Releasing_an_unparented_element_frees_it_cleanly()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        // Arrange
        var element = ElementFactory.Make("identity", null);

        // Act
        element.Release();

        // Assert
        Assert.Equal(IntPtr.Zero, element.Handle);
    }

    // TEMPORARY: reports the reference counts each binding hands back, for the CI log. Removed before merge.
    [Fact]
    public void Diagnostic_reference_counts()
    {
        if (!GStreamerAvailable())
        {
            return;
        }

        var element = ElementFactory.Make("identity", null);
        var elementCount = ReferenceCount(element.Handle);
        var pipeline = new Pipeline("diag");
        var pipelineCount = ReferenceCount(pipeline.Handle);
        var bus = pipeline.Bus;
        var busHandle = bus.Handle;
        var busCount = ReferenceCount(busHandle);
        bus.Release();
        var busAfter = ReferenceCount(busHandle);
        pipeline.Destroy();
        element.Release();

        Assert.Fail(
            $"REFCOUNT-DIAG binding={typeof(Gst.Object).Assembly.GetName().Name} os={RuntimeInformation.OSDescription} " +
            $"element={elementCount} pipeline={pipelineCount} bus={busCount} busAfterRelease={busAfter}");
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
