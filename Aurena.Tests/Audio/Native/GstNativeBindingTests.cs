// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using Aurena.Audio.GStreamer.Native;
using Xunit.Abstractions;

namespace Aurena.Tests.Audio.Native;

// Aurena's own GStreamer binding against the real library. Each test returns early (green) where GStreamer is
// not installed, as the other real-GStreamer tests do.
public sealed class GstNativeBindingTests(ITestOutputHelper output)
{
    private const string ThreeTinyBuffers =
        "audiotestsrc num-buffers=3 samplesperbuffer=100 ! audio/x-raw,format=S16LE,rate=8000,channels=1 "
        + "! appsink name=sink sync=false";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Fact]
    public void Initialising_reports_a_version_no_older_than_the_supported_floor()
    {
        if (!Available())
        {
            return;
        }

        // Act
        var version = GstNative.Init();
        output.WriteLine($"GStreamer {version}");

        // Assert
        Assert.True(version >= GstNative.MinimumSupported, $"GStreamer {version}");
    }

    [Fact]
    public void A_made_element_holds_exactly_one_reference_and_releases_it_once()
    {
        if (!Available())
        {
            return;
        }

        // Arrange
        using var element = GstElement.Make("identity")!;

        // Act
        var whileHeldOnce = RefCount(element);
        int whileHeldTwice;
        using (GstObjectHandle.Ref(element.Pointer)!)
        {
            whileHeldTwice = RefCount(element);
        }

        // Assert
        Assert.Equal(1, whileHeldOnce);
        Assert.Equal(2, whileHeldTwice);
        Assert.Equal(1, RefCount(element));
    }

    [Fact]
    public void An_unknown_element_is_null_rather_than_an_exception()
    {
        if (!Available())
        {
            return;
        }

        // Act
        var element = GstElement.Make("no-such-element-anywhere");

        // Assert
        Assert.Null(element);
    }

    [Fact]
    public void A_pipeline_that_cannot_be_parsed_throws_with_gstreamers_message()
    {
        if (!Available())
        {
            return;
        }

        // Act
        var thrown = Assert.Throws<GstException>(() => GstElement.ParseLaunch("no-such-element-anywhere ! fakesink"));

        // Assert
        Assert.Contains("no-such-element-anywhere", thrown.Message);
    }

    [Fact]
    public void A_source_that_cannot_open_posts_an_error_on_the_bus()
    {
        if (!Available())
        {
            return;
        }

        // Arrange
        using var pipeline = GstElement.ParseLaunch("filesrc location=/no/such/file.flac ! fakesink");
        using var bus = pipeline.GetBus();

        // Act
        pipeline.SetState(GstState.Paused);
        using var message = bus.TimedPop(Timeout, GstMessageType.Error);
        pipeline.SetState(GstState.Null);

        // Assert
        Assert.NotNull(message);
        Assert.Equal(GstMessageType.Error, message.Type);
        Assert.False(string.IsNullOrWhiteSpace(message.ParseError()));
    }

    [Fact]
    public void An_appsink_hands_over_every_buffer_with_its_negotiated_caps()
    {
        if (!Available())
        {
            return;
        }

        // Arrange
        using var pipeline = GstElement.ParseLaunch(ThreeTinyBuffers);
        using var sinkElement = pipeline.GetByName("sink")!;
        var sink = new GstAppSink(sinkElement);
        var sizes = new List<int>();
        var rate = 0;

        // Act
        pipeline.SetState(GstState.Playing);
        while (sink.TryPullSample(Timeout) is { } sample)
        {
            using (sample)
            using (var caps = sample.GetCaps())
            {
                sizes.Add(sample.ToArray().Length);
                if (caps!.TryGetStructure(0, out var structure))
                {
                    structure.TryGetInt("rate", out rate);
                }
            }
        }

        pipeline.SetState(GstState.Null);

        // Assert
        Assert.Equal([200, 200, 200], sizes);
        Assert.Equal(8000, rate);
    }

    [Fact]
    public void An_appsink_callback_runs_for_every_buffer_from_the_streaming_thread()
    {
        if (!Available())
        {
            return;
        }

        // Arrange
        using var pipeline = GstElement.ParseLaunch(ThreeTinyBuffers);
        using var sinkElement = pipeline.GetByName("sink")!;
        using var bus = pipeline.GetBus();
        var testThread = Environment.CurrentManagedThreadId;
        var samples = 0;
        var offThread = true;
        new GstAppSink(sinkElement).SetNewSampleCallback(sink =>
        {
            using var sample = sink.TryPullSample(TimeSpan.Zero);
            Interlocked.Increment(ref samples);
            offThread &= Environment.CurrentManagedThreadId != testThread;
            return GstFlowReturn.Ok;
        });

        // Act
        pipeline.SetState(GstState.Playing);
        using var end = bus.TimedPop(Timeout, GstMessageType.Eos | GstMessageType.Error);
        pipeline.SetState(GstState.Null);

        // Assert
        Assert.Equal(GstMessageType.Eos, end?.Type);
        Assert.Equal(3, samples);
        Assert.True(offThread);
    }

    // Pipelines built, run and released from several threads at once, the shape that aborted the suites on the
    // old binding. With one reference per handle and no signal closures there is nothing to race.
    [Fact]
    public void Pipelines_built_and_released_on_many_threads_at_once_tear_down_cleanly()
    {
        if (!Available())
        {
            return;
        }

        // Act
        var finished = 0;
        Parallel.For(0, 200, new ParallelOptions { MaxDegreeOfParallelism = 8 }, _ =>
        {
            using var pipeline = GstElement.ParseLaunch("fakesrc num-buffers=2 ! fakesink");
            using var bus = pipeline.GetBus();
            pipeline.SetState(GstState.Playing);
            using var end = bus.TimedPop(Timeout, GstMessageType.Eos | GstMessageType.Error);
            pipeline.SetState(GstState.Null);
            if (end?.Type == GstMessageType.Eos)
            {
                Interlocked.Increment(ref finished);
            }
        });

        // Assert
        Assert.Equal(200, finished);
    }

    // GObject keeps its reference count at offset 8 on 64-bit, after the type-instance pointer.
    private static int RefCount(GstElement element) => Marshal.ReadInt32(element.Pointer, 8);

    private static bool Available()
    {
        try
        {
            GstNative.Init();
            return true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or GstException)
        {
            return false;
        }
    }
}
