// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Engine;
using Aurena.Core;
using Aurena.Audio.GStreamer.Native;

namespace Albums.Plugin.Tests;

// The engine and its provider share one answer to "what does this track's path point at, and can it be opened?".
// The pipeline's own states are translated into the engine's vocabulary at the provider, so the engine never
// names a GStreamer type.
public sealed class PlaybackUriTests
{
    [Theory]
    [InlineData("http://example.test/episode.mp3")]
    [InlineData("https://example.test/episode.mp3")]
    public void AStreamedTrack_IsPlayableWithoutAFileOnDisk_AndKeepsItsUrl(string url)
    {
        // Act
        var resolved = PlaybackUri.Resolve(url);

        // Assert
        Assert.True(resolved.IsPlayable);
        Assert.Equal(url, resolved.Uri);
    }

    [Fact]
    public void ALocalTrackThatIsMissing_IsNotPlayable()
    {
        // Act
        var resolved = PlaybackUri.Resolve(Path.Combine(Path.GetTempPath(), "aurena-missing-" + Guid.NewGuid() + ".flac"));

        // Assert
        Assert.False(resolved.IsPlayable);
    }

    [Fact]
    public void ALocalTrackThatExists_IsPlayableAndOpenedAsAFileUri()
    {
        // Arrange
        var path = Path.Combine(Path.GetTempPath(), "aurena-present-" + Guid.NewGuid() + ".flac");
        File.WriteAllBytes(path, [0]);
        try
        {
            // Act
            var resolved = PlaybackUri.Resolve(path);

            // Assert
            Assert.True(resolved.IsPlayable);
            Assert.StartsWith("file://", resolved.Uri);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(GstState.Playing, PlayerState.Playing)]
    [InlineData(GstState.Paused, PlayerState.Paused)]
    [InlineData(GstState.Null, PlayerState.NoMedia)]
    [InlineData(GstState.VoidPending, PlayerState.NoMedia)]
    public void APipelineState_IsTranslatedToThePlayersOwnState(GstState pipeline, PlayerState expected)
        => Assert.Equal(expected, AlbumPcmProvider.ToPlayerState(pipeline));
}
