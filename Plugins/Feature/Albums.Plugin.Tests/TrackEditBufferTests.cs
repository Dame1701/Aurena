// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Models;
using Albums.Plugin.Tracks;

namespace Albums.Plugin.Tests;

// The text the edit boxes of a track row hold: where it starts, how typed numbers are held, and what applying it
// does to the track model.
public class TrackEditBufferTests
{
    [Fact]
    public void StartsAsWhatTheTrackHolds_WithNumbersHeldAsOneToNinetyNine()
    {
        // Arrange
        var track = new AlbumTrack("a.flac") { Name = "song", Index = 0, DiscNumber = 120 };

        // Act
        var buffer = new TrackEditBuffer(track);

        // Assert
        Assert.Equal("song", buffer.Name);
        Assert.Equal("1", buffer.Index);
        Assert.Equal("99", buffer.DiscNumber);
    }

    [Theory]
    [InlineData("150", "99")]
    [InlineData("-3", "1")]
    [InlineData("7", "7")]
    [InlineData("A-side", "A-side")]
    [InlineData("", "")]
    public void TypedNumbersAreClamped_AndNonNumbersAreLeftAsTyped(string typed, string held)
    {
        // Arrange
        var buffer = new TrackEditBuffer(new AlbumTrack("a.flac") { Index = 1, DiscNumber = 1 });

        // Act
        buffer.Index = typed;

        // Assert
        Assert.Equal(held, buffer.Index);
    }

    [Fact]
    public void Reset_ReturnsToWhatTheTrackHolds()
    {
        // Arrange
        var track = new AlbumTrack("a.flac") { Name = "song", Index = 3, DiscNumber = 2 };
        var buffer = new TrackEditBuffer(track);
        buffer.Name = "other";
        buffer.Index = "9";

        // Act
        buffer.Reset(track);

        // Assert
        Assert.Equal("song", buffer.Name);
        Assert.Equal("3", buffer.Index);
        Assert.Equal("2", buffer.DiscNumber);
    }
}
