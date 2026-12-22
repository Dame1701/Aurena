// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Tracks;

namespace Albums.Plugin.Tests;

// The track-info dialog's file section is filled in by probing the file in the background. The probe is a
// seam, so these run without GStreamer.
public sealed class TrackInfoViewModelTests
{
    [Fact]
    public async Task A_probed_file_fills_in_the_file_section()
    {
        // Arrange
        var info = new TrackFileInfo("FLAC", "FLAC", 900, true, 2, 44100, 16);
        var viewModel = CreateViewModel(_ => info);

        // Act
        await viewModel.StartInspectionAsync();

        // Assert
        Assert.Equal("FLAC", viewModel.FileCodec);
        Assert.Equal("~900 kbps", viewModel.FileBitrate);
        Assert.Equal("2 (Stereo)", viewModel.FileChannels);
        Assert.False(viewModel.IsInspecting);
        Assert.False(viewModel.InspectionFailed);
    }

    [Fact]
    public async Task A_file_the_probe_cannot_read_is_reported_as_failed()
    {
        // Arrange
        var viewModel = CreateViewModel(_ => null);

        // Act
        await viewModel.StartInspectionAsync();

        // Assert
        Assert.True(viewModel.InspectionFailed);
        Assert.False(viewModel.IsInspecting);
        Assert.Equal("—", viewModel.FileCodec);
    }

    [Fact]
    public async Task The_probe_is_given_the_files_absolute_path()
    {
        // Arrange
        string? probedPath = null;
        var viewModel = CreateViewModel(path =>
        {
            probedPath = path;
            return null;
        });

        // Act
        await viewModel.StartInspectionAsync();

        // Assert
        Assert.Equal("/pool/Artist/Album/01.flac", probedPath);
    }

    private static TrackInfoViewModel CreateViewModel(Func<string, TrackFileInfo?> probe)
        => new("One", "/pool/Artist/Album/01.flac", null, "Album", "Artist", new FakeAudioFileProbe(probe));

    private sealed class FakeAudioFileProbe(Func<string, TrackFileInfo?> probe) : IAudioFileProbe
    {
        public TrackFileInfo? Probe(string filePath) => probe(filePath);
    }
}
