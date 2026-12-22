// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Tracks;

namespace Albums.Plugin.Tests;

// What the track-info dialog calls a file, mapped from the caps names a Discoverer reports. Every caps name
// below is one GStreamer really emits for a file of that kind — measured against the framework this repo
// bundles — and several are not the obvious spelling: APE's container is application/x-ape, and gst-libav's
// parsers rename what they emit (audio/x-ffmpeg-parsed-ape), so guessing gets these wrong.
public sealed class ProbeFormatNamesTests
{
    [Theory]
    [InlineData("audio/ogg", "OGG")]
    [InlineData("audio/flac", "FLAC")]
    [InlineData("video/quicktime", "M4A")]
    [InlineData("audio/x-aiff", "AIFF")]
    [InlineData("audio/x-wavpack", "WavPack")]
    [InlineData("application/x-ape", "APE")]
    [InlineData("audio/x-musepack", "Musepack")]
    [InlineData("audio/x-ttafile", "TTA")]
    public void The_container_is_the_name_a_listener_knows_the_file_by(string capsName, string expected)
    {
        // Arrange & Act
        var container = ProbeFormatNames.Container(capsName);

        // Assert
        Assert.Equal(expected, container);
    }

    [Fact]
    public void An_unmapped_container_falls_back_to_its_caps_name()
    {
        // Arrange & Act
        var container = ProbeFormatNames.Container("audio/x-not-a-real-container");

        // Assert
        Assert.Equal("audio/x-not-a-real-container", container);
    }

    [Theory]
    [InlineData("audio/x-flac", "FLAC")]
    [InlineData("audio/x-alac", "ALAC")]
    [InlineData("audio/x-raw", "PCM")]
    [InlineData("audio/x-aiff", "PCM")]
    [InlineData("audio/x-wavpack", "WavPack")]
    [InlineData("audio/x-ffmpeg-parsed-ape", "APE")]
    [InlineData("audio/x-ffmpeg-parsed-musepack", "Musepack")]
    [InlineData("audio/x-tta", "TTA")]
    public void The_codec_is_the_name_a_listener_knows_the_file_by(string capsName, string expected)
    {
        // Arrange & Act
        var codec = ProbeFormatNames.Codec(capsName, null, null);

        // Assert
        Assert.Equal(expected, codec);
    }

    [Theory]
    [InlineData(1, null, "MP1")]
    [InlineData(2, null, "MP2")]
    [InlineData(3, null, "MP3")]
    [InlineData(null, 4, "AAC")]
    [InlineData(null, 1, "MPEG Audio")]
    [InlineData(null, null, "MPEG Audio")]
    public void The_layer_not_the_version_separates_the_mpeg_family(int? layer, int? mpegVersion, string expected)
    {
        // Arrange & Act
        var codec = ProbeFormatNames.Codec("audio/mpeg", layer, mpegVersion);

        // Assert
        Assert.Equal(expected, codec);
    }

    [Theory]
    [InlineData("FLAC")]
    [InlineData("ALAC")]
    [InlineData("PCM")]
    [InlineData("APE")]
    [InlineData("WavPack")]
    [InlineData("TTA")]
    public void A_lossless_codec_carries_a_bit_depth(string codec)
    {
        // Arrange & Act
        var carriesBitDepth = ProbeFormatNames.CarriesBitDepth(codec);

        // Assert
        Assert.True(carriesBitDepth);
    }

    // Musepack is the near miss in the new formats: it keeps lossless company but is lossy, so the width its
    // decoder hands over is exactly the number that must not be shown as the file's own.
    [Theory]
    [InlineData("Musepack")]
    [InlineData("MP3")]
    [InlineData("AAC")]
    [InlineData("Vorbis")]
    [InlineData("Opus")]
    public void A_lossy_codec_carries_no_bit_depth(string codec)
    {
        // Arrange & Act
        var carriesBitDepth = ProbeFormatNames.CarriesBitDepth(codec);

        // Assert
        Assert.False(carriesBitDepth);
    }
}
