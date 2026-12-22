// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using Albums.Plugin.MediaScan;
using Microsoft.Extensions.Logging.Abstractions;
using AlbumSidecar = Albums.Plugin.Metadata.AlbumSidecar;
using TagLibFile = TagLib.File;
using TrackSidecar = Albums.Plugin.Metadata.TrackSidecar;

namespace Albums.Plugin.Tests;

// AlbumTagWriter pushes sidecar metadata back into the audio files' own tags. Real WAV files and a real
// TagLib reader, so what is asserted is what a later scan would read back out of the file.
public sealed class AlbumTagWriterTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"aurena_tagwriter_{Guid.NewGuid():N}");

    public AlbumTagWriterTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public async Task WriteTagsFromSidecars_AlbumWithOriginalReleaseDate_WritesTheYearTheScanWouldRead()
    {
        // Arrange
        var track = Path.Combine(_root, "01.wav");
        WavFixture.Write(track, "One", "An Album", "An Artist", 1);
        var albumSidecar = new AlbumSidecar
        {
            ReleaseName = "An Album",
            ReleaseDate = "2005",
            OriginalReleaseDate = "1999"
        };
        var trackSidecar = new TrackSidecar
        {
            Title = "One"
        };

        // Act
        await new AlbumTagWriter(NullLogger<AlbumTagWriter>.Instance).WriteTagsFromSidecarsAsync(
            [(track, "One", trackSidecar)], albumSidecar, new Progress<(int, string)>(), CancellationToken.None);

        // Assert
        using var file = TagLibFile.Create(track);
        Assert.Equal(1999u, file.Tag.Year);
    }
}
