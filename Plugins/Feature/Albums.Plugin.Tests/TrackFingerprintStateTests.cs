// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.ComponentModel;
using Albums.Plugin.Tracks;

namespace Albums.Plugin.Tests;

// What a track row shows of the fingerprint scan: which result icon is lit, and when the row's spinner and the
// album-wide "scan running" flag are on.
public sealed class TrackFingerprintStateTests
{
    [Theory]
    [InlineData("Matched", true, false, false)]
    [InlineData("LowConfidence", false, true, false)]
    [InlineData("NoMatch", false, false, true)]
    [InlineData("Failed", false, false, true)]
    [InlineData("None", false, false, false)]
    public void Show_LightsTheIconForTheStatus(
        string statusName, bool matched, bool lowConfidence, bool failed)
    {
        // Arrange
        var state = new TrackFingerprintState();

        // Act
        state.Show(Enum.Parse<TrackFingerprintStatus>(statusName), "why");

        // Assert
        Assert.Equal(matched, state.ShowMatched);
        Assert.Equal(lowConfidence, state.ShowLowConfidence);
        Assert.Equal(failed, state.ShowFailed);
        Assert.Equal("why", state.Tooltip);
    }

    [Fact]
    public void Show_RaisesTheIconFlagsSoTheViewUpdates()
    {
        // Arrange
        var state = new TrackFingerprintState();
        var raised = new List<string?>();
        ((INotifyPropertyChanged)state).PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        // Act
        state.Show(TrackFingerprintStatus.Matched, "ok");

        // Assert
        Assert.Contains(nameof(TrackFingerprintState.ShowMatched), raised);
        Assert.Contains(nameof(TrackFingerprintState.ShowFailed), raised);
    }

    [Fact]
    public void ARowIsScanningUntilItsResultArrives_AndTheScanRunsUntilItEnds()
    {
        // Arrange
        var state = new TrackFingerprintState();

        // Act / Assert
        state.BeginScan();
        Assert.True(state.IsScanning);
        Assert.True(state.IsScanRunning);

        state.Identified(TrackFingerprintStatus.Matched, "ok");
        Assert.False(state.IsScanning);
        Assert.True(state.IsScanRunning);

        state.EndScan();
        Assert.False(state.IsScanRunning);
    }

    [Fact]
    public void Clear_ShowsNothingAndStopsTheRowSpinner()
    {
        // Arrange
        var state = new TrackFingerprintState();
        state.BeginScan();
        state.Show(TrackFingerprintStatus.Failed, "old");

        // Act
        state.Clear();

        // Assert
        Assert.Equal(TrackFingerprintStatus.None, state.Status);
        Assert.Empty(state.Tooltip);
        Assert.False(state.IsScanning);
    }
}
