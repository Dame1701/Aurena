// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Engine;
using Aurena.Audio.GStreamer.Native;
using Aurena.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace Albums.Plugin.Tests;

// The probe reading a real decode: the probe's element sits between a decoder and a sink, as it sits in
// playbin's audio-filter slot, and the pipeline's own tag messages are fed to it. Returns early (green) where
// GStreamer is not installed.
public sealed class SourceFormatProbeTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly List<AudioSourceFormat> _resolved = [];
    private string? _flac;

    public void Dispose()
    {
        if (_flac is not null)
        {
            File.Delete(_flac);
        }
    }

    [Fact]
    public void A_prerolled_flac_decode_resolves_to_the_files_own_format()
    {
        if (!NativeMedia.Available)
        {
            return;
        }

        // Arrange
        _flac = NativeMedia.Render("flacenc", "flac", "audio/x-raw,format=S16LE,rate=48000,channels=1");
        using var probe = new SourceFormatProbe(NullLogger.Instance);
        probe.Resolved += _resolved.Add;
        using var pipeline = BuildDecode(probe, _flac);
        using var bus = pipeline.GetBus();

        // Act
        pipeline.SetState(GstState.Paused);
        pipeline.GetState(out _, Timeout);
        while (bus.TimedPop(TimeSpan.Zero, GstMessageType.Tag) is { } message)
        {
            using (message)
            using (var tags = message.ParseTag())
            {
                probe.NoteTags(tags.View);
            }
        }

        probe.Report();
        pipeline.SetState(GstState.Null);

        // Assert
        Assert.Equal(new AudioSourceFormat("FLAC", 48000, 16, 1), _resolved.LastOrDefault());
    }

    [Fact]
    public void Nothing_is_reported_before_the_decoder_has_negotiated()
    {
        if (!NativeMedia.Available)
        {
            return;
        }

        // Arrange
        using var probe = new SourceFormatProbe(NullLogger.Instance);
        probe.Resolved += _resolved.Add;

        // Act
        probe.Report();

        // Assert
        Assert.Empty(_resolved);
    }

    private static GstElement BuildDecode(SourceFormatProbe probe, string file)
    {
        var pipeline = GstElement.Make("pipeline")!;
        using var decode = GstElement.ParseBin($"filesrc location=\"{file.Replace('\\', '/')}\" ! flacparse ! flacdec");
        using var filter = GstElement.Borrow(probe.Element.Handle);
        using var sink = GstElement.Make("fakesink")!;
        pipeline.Add(decode);
        pipeline.Add(filter);
        pipeline.Add(sink);
        decode.Link(filter);
        filter.Link(sink);
        return pipeline;
    }
}
