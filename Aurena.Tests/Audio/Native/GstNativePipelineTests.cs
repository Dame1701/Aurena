// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.GStreamer.Native;

namespace Aurena.Tests.Audio.Native;

// The pipeline-building half of Aurena's own GStreamer binding, against the real library: what the encoder,
// the loudness analyser and the track splitter are built from. Each test returns early (green) where GStreamer
// is not installed, as the other real-GStreamer tests do.
public sealed class GstNativePipelineTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"aurena-gstnative-{Guid.NewGuid():N}");

    public GstNativePipelineTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void A_property_the_element_does_not_have_is_an_error_not_a_log_line()
    {
        if (!Available())
        {
            return;
        }

        // Arrange
        using var element = GstElement.MakeRequired("fakesink");

        // Act
        var error = Assert.Throws<GstException>(() => element["no-such-property"] = true);

        // Assert
        Assert.Contains("no-such-property", error.Message);
    }

    [Fact]
    public async Task Bytes_pushed_into_an_appsrc_come_out_of_an_appsink_in_order_then_the_stream_ends()
    {
        if (!Available())
        {
            return;
        }

        // Arrange: properties of each kind the encoders set -- a caps string, a bool, an enum nick, a uint.
        using var pipeline = GstPipeline.Create("push-and-pull");
        var src = pipeline.Add("appsrc");
        src["caps"] = "audio/x-raw,format=S16LE,layout=interleaved,rate=8000,channels=1";
        src["block"] = true;
        src["format"] = "time";
        var sink = pipeline.Add("appsink");
        sink["sync"] = false;
        sink["emit-signals"] = false;
        sink["max-buffers"] = 8u;
        src.Link(sink);

        var appSink = new GstAppSink(sink);
        var pcm = Enumerable.Range(0, 40_000).Select(i => (byte)(i % 251)).ToArray();
        pipeline.SetState(GstState.Playing);

        // Act: the pump reads the stream in chunks and pushes each, then ends the stream.
        var pump = Task.Run(() => new GstAppSrc(src).PumpAsync(new MemoryStream(pcm), CancellationToken.None));
        var received = new List<byte>();
        while (true)
        {
            using var sample = appSink.TryPullSample(Timeout);
            if (sample is null)
            {
                break;
            }

            received.AddRange(sample.ToArray());
        }

        await pump;

        // Assert
        Assert.Equal(pcm, received);
    }

    [Fact]
    public void A_linked_bin_passes_data_through_the_elements_it_wraps()
    {
        if (!Available())
        {
            return;
        }

        // Arrange: two identities in a bin, seen from outside as one element with sink and src pads.
        using var pipeline = GstPipeline.Create("bin");
        var src = pipeline.Add("appsrc");
        src["caps"] = "audio/x-raw,format=S16LE,layout=interleaved,rate=8000,channels=1";
        src["format"] = "time";
        var bin = pipeline.Add(GstElement.LinkedBin("wrapped", GstElement.MakeRequired("identity"), GstElement.MakeRequired("identity")));
        var sink = pipeline.Add("appsink");
        sink["sync"] = false;
        src.Link(bin);
        bin.Link(sink);

        pipeline.SetState(GstState.Playing);

        // Act
        var appSrc = new GstAppSrc(src);
        appSrc.PushBuffer([1, 2, 3, 4]);
        appSrc.EndOfStream();
        using var sample = new GstAppSink(sink).TryPullSample(Timeout);

        // Assert
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, sample?.ToArray());
    }

    [Fact]
    public async Task Decodebin_audio_is_linked_when_its_pad_appears_and_the_file_decodes_to_the_end()
    {
        if (!Available())
        {
            return;
        }

        // Arrange: a real WAV, so decodebin has a stream to find and its pad only appears once it has.
        var wav = Path.Combine(_root, "tone.wav");
        await RenderTone(wav);

        using var pipeline = GstPipeline.Create("decode");
        var src = pipeline.Add("filesrc");
        src.SetText("location", wav);
        var decode = pipeline.Add("decodebin");
        var convert = pipeline.Add("audioconvert");
        var sink = pipeline.Add("fakesink");
        sink["sync"] = false;
        src.Link(decode);
        decode.LinkAudioPadsTo(convert);
        convert.Link(sink);

        // Act
        pipeline.SetState(GstState.Playing);
        using var message = pipeline.Bus.TimedPop(Timeout, GstMessageType.Eos | GstMessageType.Error);

        // Assert: end-of-stream, not "not-linked".
        Assert.Equal(GstMessageType.Eos, message?.Type);
    }

    [Fact]
    public async Task A_paused_pipeline_reports_its_duration_and_accepts_a_segment_seek()
    {
        if (!Available())
        {
            return;
        }

        // Arrange
        var wav = Path.Combine(_root, "tone.wav");
        await RenderTone(wav);
        using var pipeline = GstPipeline.Parse($"filesrc location=\"{wav.Replace("\\", "\\\\")}\" ! decodebin ! audioconvert ! fakesink sync=false");
        pipeline.SetState(GstState.Paused);
        pipeline.GetState(out _, Timeout);

        // Act
        var duration = pipeline.QueryDuration();
        var seeked = pipeline.SeekSegment(100_000_000, 300_000_000);
        pipeline.SetState(GstState.Playing);
        using var message = pipeline.Bus.TimedPop(Timeout, GstMessageType.Eos | GstMessageType.Error);

        // Assert: a one-second tone, and a seek that plays its 100-300 ms and ends there.
        Assert.InRange(duration ?? 0, 900_000_000, 1_100_000_000);
        Assert.True(seeked);
        Assert.Equal(GstMessageType.Eos, message?.Type);
        Assert.InRange(pipeline.QueryPosition() ?? 0, 290_000_000, 310_000_000);
    }

    [Fact]
    public void An_element_can_be_set_as_the_value_of_another_elements_property()
    {
        if (!Available())
        {
            return;
        }

        // Arrange
        using var pipeline = GstPipeline.Own(GstElement.MakeRequired("playbin"));
        using var fakeSink = GstElement.MakeRequired("fakesink");

        // Act and assert: playbin takes the sink as its audio output without complaint, and the references
        // on each side stay independent (the test host aborts on a bad release).
        pipeline["audio-sink"] = fakeSink;
    }

    [Fact]
    public void A_registry_factory_reports_its_name_and_a_rank_that_can_be_changed_and_restored()
    {
        if (!Available())
        {
            return;
        }

        // Arrange
        using var factory = GstElementFactory.Find("fakesink")!;
        var original = factory.Rank;

        try
        {
            // Act
            factory.Rank = 7;

            // Assert
            Assert.Equal("fakesink", factory.Name);
            Assert.Equal(7u, factory.Rank);
        }
        finally
        {
            factory.Rank = original;
        }
    }

    [Fact]
    public void Listing_decoders_that_accept_a_type_finds_only_those_that_accept_it()
    {
        if (!Available())
        {
            return;
        }

        // Arrange
        using var flacCaps = GstCaps.Parse("audio/x-flac");

        // Act
        var names = GstElementFactory.List(1UL << 0 | 1UL << 50, 0)
            .Select(factory =>
            {
                using (factory)
                {
                    return factory.CanSinkAnyCaps(flacCaps) ? factory.Name : null;
                }
            })
            .Where(name => name is not null)
            .ToList();

        // Assert
        Assert.Contains(names, name => name is "flacdec" or "avdec_flac");
        Assert.DoesNotContain("mpg123audiodec", names);
    }

    private static async Task RenderTone(string path)
    {
        // A second of 440 Hz, written by GStreamer itself so the file is a real WAV.
        using var pipeline = GstPipeline.Parse(
            $"audiotestsrc num-buffers=10 samplesperbuffer=4410 ! audio/x-raw,rate=44100,channels=1 ! wavenc ! filesink location=\"{path.Replace("\\", "\\\\")}\"");
        pipeline.SetState(GstState.Playing);
        using var message = pipeline.Bus.TimedPop(Timeout, GstMessageType.Eos | GstMessageType.Error);
        Assert.Equal(GstMessageType.Eos, message?.Type);
        await Task.CompletedTask;
    }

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
