// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace Subsonic.Plugin.Tests;

// The content type a passthrough stream is served with. It matters more than it looks: the
// application/octet-stream fallback is one some clients refuse outright, so a format the library happily
// imports can be unplayable over Subsonic purely for want of a line in this map.
public sealed class SubsonicFormatTests
{
    [Theory]
    [InlineData(".flac", "audio/flac")]
    [InlineData(".mp3", "audio/mpeg")]
    [InlineData(".AIFF", "audio/aiff")]
    [InlineData(".aif", "audio/aiff")]
    [InlineData(".wv", "audio/x-wavpack")]
    [InlineData(".ape", "audio/x-ape")]
    [InlineData(".mpc", "audio/x-musepack")]
    [InlineData(".mpp", "audio/x-musepack")]
    [InlineData(".tta", "audio/x-tta")]
    public void An_audio_extension_is_served_as_its_own_type(string extension, string expected)
    {
        // Arrange & Act
        var contentType = SubsonicFormat.ContentTypeFor(extension);

        // Assert
        Assert.Equal(expected, contentType);
    }

    [Fact]
    public void Every_extension_the_library_scans_has_a_type_of_its_own()
    {
        // Arrange
        var scannedExtensions = FileTypes.MusicExtensions;

        // Act
        var servedAsOpaqueBytes = scannedExtensions
            .Where(ext => SubsonicFormat.ContentTypeFor($".{ext}") == "application/octet-stream")
            .ToArray();

        // Assert
        Assert.Empty(servedAsOpaqueBytes);
    }

    [Fact]
    public void An_unknown_extension_falls_back_to_opaque_bytes()
    {
        // Arrange & Act
        var contentType = SubsonicFormat.ContentTypeFor(".notaformat");

        // Assert
        Assert.Equal("application/octet-stream", contentType);
    }
}
