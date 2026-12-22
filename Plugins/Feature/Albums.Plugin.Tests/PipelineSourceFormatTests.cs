// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Engine;

namespace Albums.Plugin.Tests;

// What the transport says the playing file is, read from the pipeline already playing it: the codec from
// the `audio-codec` tag that pipeline posts on its own bus, and the rate, width and channel count from the
// caps at playbin's audio-filter — the last point in the chain that still sees the decoder's own output.
//
// Every tag string below is one GStreamer really posted for a file of that kind, not an invention: the
// mapping's whole job is to turn those into the short name a listener knows the file by.
public sealed class PipelineSourceFormatTests
{
    [Theory]
    [InlineData("Free Lossless Audio Codec (FLAC)", "FLAC")]
    [InlineData("MPEG-1 Layer 3 (MP3)", "MP3")]
    [InlineData("MPEG-1 Layer 2 (MP2)", "MP2")]
    [InlineData("MPEG-4 AAC audio", "AAC")]
    [InlineData("MPEG-4 AAC", "AAC")]
    [InlineData("Apple Lossless Audio Codec (ALAC)", "ALAC")]
    [InlineData("Vorbis", "Vorbis")]
    [InlineData("Opus", "Opus")]
    [InlineData("Uncompressed 24-bit PCM audio", "PCM")]
    [InlineData("Windows Media Audio 9", "WMA")]
    [InlineData("Monkey's Audio", "APE")]
    [InlineData("Monkey\u2019s Audio", "APE")]
    [InlineData("WavPack", "WavPack")]
    [InlineData("Wavpack lossless audio", "WavPack")]
    [InlineData("Musepack SV8", "Musepack")]
    [InlineData("TTA (True Audio)", "TTA")]
    [InlineData("True Audio", "TTA")]
    public void The_codec_is_the_name_a_listener_knows_the_file_by(string audioCodecTag, string expected)
    {
        var source = PipelineSourceFormat.From(audioCodecTag, null, "S16LE", 44100, 2);

        Assert.Equal(expected, source?.Codec);
    }

    [Theory]
    [InlineData("Free Lossless Audio Codec (FLAC)", "S16LE", 16)]
    [InlineData("Free Lossless Audio Codec (FLAC)", "S24_32LE", 24)]
    [InlineData("Free Lossless Audio Codec (FLAC)", "S32LE", 32)]
    [InlineData("Uncompressed 24-bit PCM audio", "S24LE", 24)]
    [InlineData("Uncompressed 16-bit PCM audio", "S16LE", 16)]
    [InlineData("Monkey's Audio", "S24_32LE", 24)]
    [InlineData("WavPack", "S24_32LE", 24)]
    [InlineData("TTA (True Audio)", "S16LE", 16)]
    public void A_lossless_source_carries_the_width_its_decoder_hands_over(
        string audioCodecTag, string rawFormat, int expectedDepth)
    {
        var source = PipelineSourceFormat.From(audioCodecTag, null, rawFormat, 44100, 2);

        Assert.Equal(expectedDepth, source?.BitDepth);
    }

    // A lossy stream has no depth to report: its samples are reconstructed from a transform, never stored
    // at a width. The width the decoder hands over is the decoder's own choice — mpg123 emits float — and
    // reporting that would read as a property of the file, which it is not.
    [Theory]
    [InlineData("MPEG-1 Layer 3 (MP3)", "F32LE")]
    [InlineData("MPEG-4 AAC audio", "F32LE")]
    [InlineData("Vorbis", "F32LE")]
    [InlineData("MPEG-1 Layer 3 (MP3)", "S16LE")]
    [InlineData("Musepack SV8", "S16LE")]
    public void A_lossy_source_reports_no_depth(string audioCodecTag, string rawFormat)
    {
        var source = PipelineSourceFormat.From(audioCodecTag, null, rawFormat, 44100, 2);

        Assert.Equal(0, source?.BitDepth);
    }

    // The bus carries stereo whatever the file is, so the channel count has to be read before the upmix —
    // which is the point of reading it at the audio-filter rather than at the sink.
    [Fact]
    public void The_channel_count_is_the_files_own_not_the_buss()
    {
        var source = PipelineSourceFormat.From("MPEG-1 Layer 3 (MP3)", null, "F32LE", 44100, 1);

        Assert.Equal(1, source?.ChannelCount);
    }

    [Fact]
    public void The_rate_is_the_files_own()
    {
        var source = PipelineSourceFormat.From("Free Lossless Audio Codec (FLAC)", null, "S32LE", 96000, 2);

        Assert.Equal(96000, source?.SampleRate);
    }

    // Nothing has been negotiated yet — there is no answer to give, and a zeroed one would read as a
    // 0 kHz file rather than as "not known yet".
    [Theory]
    [InlineData(0, 2)]
    [InlineData(44100, 0)]
    public void Nothing_negotiated_yet_is_no_answer(int rate, int channels)
    {
        Assert.Null(PipelineSourceFormat.From("Free Lossless Audio Codec (FLAC)", null, "S16LE", rate, channels));
    }

    // Tags and preroll arrive in either order. What the stream is can be answered as soon as the caps are
    // known, so the rate is reported straight away and the codec fills in when its tag lands; the transport
    // already treats an empty codec as nothing to show.
    [Fact]
    public void The_stream_is_reported_before_its_codec_tag_arrives()
    {
        var source = PipelineSourceFormat.From(null, null, "S16LE", 96000, 2);

        Assert.Equal(string.Empty, source?.Codec);
        Assert.Equal(96000, source?.SampleRate);
    }

    // An AIFF holds raw PCM, so nothing decodes it and no element posts an `audio-codec` tag: the container
    // tag is the only thing that names the file, and its codec is PCM — what a WAV already reads as.
    [Theory]
    [InlineData("S16LE", 16)]
    [InlineData("S24_32LE", 24)]
    public void A_container_of_raw_pcm_reads_as_pcm_with_its_width(string rawFormat, int expectedDepth)
    {
        var source = PipelineSourceFormat.From(
            null, "Audio Interchange File Format (AIFF)", rawFormat, 44100, 2);

        Assert.Equal("PCM", source?.Codec);
        Assert.Equal(expectedDepth, source?.BitDepth);
    }

    // The container tag is posted for compressed files too — a WavPack file reports "APE tag" for its APEv2
    // block — so reading it as the codec would name the wrapper, and would do it in the window before the
    // real codec tag arrived.
    [Fact]
    public void A_compressed_files_container_tag_is_never_read_as_its_codec()
    {
        var beforeTheCodecTagArrives = PipelineSourceFormat.From(null, "APE tag", "S16LE", 44100, 2);
        var afterIt = PipelineSourceFormat.From("Wavpack", "APE tag", "S16LE", 44100, 2);

        Assert.Equal(string.Empty, beforeTheCodecTagArrives?.Codec);
        Assert.Equal("WavPack", afterIt?.Codec);
    }

    // A codec we have no short name for is still named — by whatever the pipeline called it, which is
    // better than an empty chip. Its depth stays unreported: we only know which codecs quantise samples
    // for the ones we recognise.
    //
    // The example used to be "True Audio (TTA)", which stopped being unrecognised when TTA was added.
    // Shorten takes its place: gst-libav decodes `.shn` and would name it exactly like this, but nothing
    // in the library scans the extension, so it is genuinely a codec with no short name here.
    [Fact]
    public void An_unrecognised_codec_is_reported_as_the_pipeline_named_it()
    {
        var source = PipelineSourceFormat.From("Shorten", null, "S16LE", 44100, 2);

        Assert.Equal("Shorten", source?.Codec);
        Assert.Equal(0, source?.BitDepth);
    }
}
