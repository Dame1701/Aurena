// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using System.Runtime.InteropServices;
using Aurena.Audio.GStreamer;
using Aurena.Audio.GStreamer.Native;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.Audio.Native;

// The binding surface playback uses: the bus watch, timestamped appsrc pushes, the need-data callback, buffer
// probes and element removal. Each test returns early (green) where GStreamer is not installed.
public sealed class GstNativePlaybackTests
{
    private const string MonoS16 = "audio/x-raw,format=S16LE,layout=interleaved,rate=8000,channels=1";
    private const int BytesPerSecond = 8000 * 2;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Fact]
    public void A_bus_watch_delivers_the_pipelines_own_messages_and_keeps_no_reference_to_them()
    {
        if (!Available())
        {
            return;
        }

        // Arrange
        using var pipeline = GstPipeline.Parse("fakesrc num-buffers=1 ! fakesink");
        var baseline = RefCount(pipeline.Pointer);
        using var delivered = new ManualResetEventSlim();
        using var watch = pipeline.Bus.Watch(message =>
        {
            if (message.Type == GstMessageType.StateChanged && message.IsFrom(pipeline))
            {
                delivered.Set();
            }
        });

        // Act
        pipeline.SetState(GstState.Ready);
        var wasDelivered = delivered.Wait(Timeout);
        var remaining = RefCountOnceSettled(pipeline.Pointer, baseline);

        // Assert
        Assert.True(wasDelivered, "the pipeline's state change never reached the watch");
        Assert.Equal(baseline, remaining);
    }

    [Fact]
    public void A_disposed_bus_watch_delivers_nothing_more()
    {
        if (!Available())
        {
            return;
        }

        // Arrange
        using var pipeline = GstPipeline.Parse("fakesrc num-buffers=1 ! fakesink");
        var calls = 0;
        var watch = pipeline.Bus.Watch(_ => Interlocked.Increment(ref calls));
        watch.Dispose();

        // Act
        pipeline.SetState(GstState.Ready);
        Thread.Sleep(300);

        // Assert
        Assert.Equal(0, Volatile.Read(ref calls));
    }

    // GStreamer has no setter for a buffer's timestamps, so they are written by field. A synced sink only waits
    // for buffers whose PTS it can read: written at the wrong offset, the stream would finish at once.
    [Fact]
    public void Timestamped_buffers_play_out_at_the_rate_their_timestamps_say()
    {
        if (!Available())
        {
            return;
        }

        // Arrange
        using var pipeline = GstPipeline.Parse($"appsrc name=src format=time caps=\"{MonoS16}\" ! fakesink sync=true");
        var src = new GstAppSrc(pipeline.Get("src")!);
        var fifth = new byte[BytesPerSecond / 5];
        const ulong fifthNs = GstClock.Second / 5;
        for (var i = 0; i < 3; i++)
        {
            src.PushBuffer(fifth, (ulong)i * fifthNs, fifthNs, discont: i == 0);
        }

        src.EndOfStream();
        var clock = Stopwatch.StartNew();

        // Act
        pipeline.SetState(GstState.Playing);
        using var end = pipeline.Bus.TimedPop(Timeout, GstMessageType.Eos | GstMessageType.Error);
        clock.Stop();

        // Assert
        Assert.Equal(GstMessageType.Eos, end?.Type);
        Assert.InRange(clock.Elapsed, TimeSpan.FromMilliseconds(450), Timeout);
    }

    [Fact]
    public void The_need_data_callback_feeds_the_pipeline_to_the_end()
    {
        if (!Available())
        {
            return;
        }

        // Arrange
        using var pipeline = GstPipeline.Parse($"appsrc name=src format=time caps=\"{MonoS16}\" ! fakesink sync=false");
        var src = new GstAppSrc(pipeline.Get("src")!);
        var pushed = 0;
        src.SetNeedDataCallback(() =>
        {
            if (Interlocked.Increment(ref pushed) > 20)
            {
                src.EndOfStream();
                return;
            }

            src.PushBuffer(new byte[320]);
        });

        // Act
        pipeline.SetState(GstState.Playing);
        using var end = pipeline.Bus.TimedPop(Timeout, GstMessageType.Eos | GstMessageType.Error);

        // Assert
        Assert.Equal(GstMessageType.Eos, end?.Type);
        Assert.True(Volatile.Read(ref pushed) > 20);
    }

    [Fact]
    public void A_buffer_probe_sees_every_byte_and_the_caps_that_describe_them()
    {
        if (!Available())
        {
            return;
        }

        // Arrange
        using var pipeline = GstPipeline.Parse($"appsrc name=src format=time caps=\"{MonoS16}\" ! fakesink name=sink sync=false");
        var seen = new List<byte>();
        string? capsName = null;
        using var pad = pipeline.Get("sink")!.GetStaticPad("sink")!;
        using var probe = pad.AddBufferProbe(buffer =>
        {
            using var caps = buffer.PadCaps();
            if (caps is not null && caps.TryGetStructure(0, out var structure))
            {
                capsName = structure.Name;
            }

            lock (seen)
            {
                seen.AddRange(buffer.Data);
            }
        });
        var src = new GstAppSrc(pipeline.Get("src")!);
        byte[] sent = [1, 2, 3, 4, 5, 6, 7, 8];
        src.PushBuffer(sent.AsSpan(0, 4));
        src.PushBuffer(sent.AsSpan(4));
        src.EndOfStream();

        // Act
        pipeline.SetState(GstState.Playing);
        using var end = pipeline.Bus.TimedPop(Timeout, GstMessageType.Eos | GstMessageType.Error);

        // Assert
        Assert.Equal(GstMessageType.Eos, end?.Type);
        Assert.Equal(sent, seen);
        Assert.Equal("audio/x-raw", capsName);
    }

    [Fact]
    public void Removing_an_element_from_a_pipeline_releases_every_reference_but_the_callers()
    {
        if (!Available())
        {
            return;
        }

        // Arrange
        using var pipeline = GstPipeline.Create("remove-test");
        var element = GstElement.MakeRequired("identity");
        using var watcher = GstObjectHandle.Ref(element.Pointer)!;
        pipeline.Add(element);

        // Act
        pipeline.Remove(element);

        // Assert
        Assert.Equal(1, RefCount(watcher.Pointer));
    }

    // The watch releases its message on the GLib loop thread a moment after the handler returns.
    private static int RefCountOnceSettled(nint pointer, int expected)
    {
        var deadline = DateTime.UtcNow + Timeout;
        var count = RefCount(pointer);
        while (count != expected && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(20);
            count = RefCount(pointer);
        }

        return count;
    }

    // GObject keeps its reference count at offset 8 on 64-bit, after the type-instance pointer.
    private static int RefCount(nint pointer) => Marshal.ReadInt32(pointer, 8);

    // The runtime also starts the GLib loop that bus watches are dispatched on.
    private static bool Available()
    {
        try
        {
            _ = new GStreamerRuntime(NullLogger<GStreamerRuntime>.Instance);
            return true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or GstException or TypeInitializationException)
        {
            return false;
        }
    }
}
