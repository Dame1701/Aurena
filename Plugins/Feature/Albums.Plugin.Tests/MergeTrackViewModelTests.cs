// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Tools.MergeAlbum;

namespace Albums.Plugin.Tests;

// The merge copies on a worker thread from a plan read on the UI thread when the user confirms, so the
// plan must hold numbers the sidecar can store however the NumericUpDown was left.
public sealed class MergeTrackViewModelTests
{
    [Fact]
    public void ToPlan_WhenTrackNumberIsNegative_UsesZero()
    {
        // Arrange
        var track = new MergeTrackViewModel(TestData.OriginalPath, false)
        {
            TrackNumber = -3
        };

        // Act
        var plan = track.ToPlan();

        // Assert
        Assert.Equal(0u, plan.TrackNumber);
    }

    [Fact]
    public void ToPlan_WhenDiscIsBlank_UsesDiscOne()
    {
        // Arrange
        var track = new MergeTrackViewModel(TestData.OriginalPath, false)
        {
            DiscNumber = null
        };

        // Act
        var plan = track.ToPlan();

        // Assert
        Assert.Equal(1u, plan.DiscNumber);
    }

    [Fact]
    public void ToPlan_ForAddedTrack_UsesTheRenamedFile()
    {
        // Arrange
        var track = new MergeTrackViewModel(TestData.OriginalPath, false)
        {
            FileName = "02 - Bonus.flac"
        };

        // Act
        var plan = track.ToPlan();

        // Assert
        Assert.Equal("02 - Bonus.flac", plan.TargetFileName);
    }

    [Fact]
    public void ToPlan_ForSourceTrack_KeepsTheOriginalFileName()
    {
        // Arrange
        var track = new MergeTrackViewModel(TestData.OriginalPath, true)
        {
            FileName = "renamed.flac"
        };

        // Act
        var plan = track.ToPlan();

        // Assert
        Assert.Equal("bonus.flac", plan.TargetFileName);
    }

    private static class TestData
    {
        public const string OriginalPath = "/music/Extra/bonus.flac";
    }
}
