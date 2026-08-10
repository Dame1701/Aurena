// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Aurena.Core.Events;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using NSubstitute;

namespace Albums.Plugin.Tests;

// Step 2 of the loudness feature: the open track list hydrates each row's Loudness from ILoudnessService
// and refreshes it in place when a TrackLoudnessChangedEvent arrives (writes come from background scans,
// never a user click). Exercised through the real TrackListViewModel (see TrackListViewModelHarness).
public sealed class TrackListViewModelLoudnessTests
{
    private static readonly Loudness Sample = new(
        TrackGainDb: -6.5,
        AlbumGainDb: -4.2,
        TrackPeak: 0.98,
        AlbumPeak: 1.01,
        IntegratedLufs: -11.5,
        ReferenceLufs: -18.0,
        Origin: LoudnessOrigin.DeepAnalysis);

    [Fact]
    public async Task Opening_an_album_hydrates_each_row_loudness_from_the_service()
    {
        // Arrange — the service already holds a measurement for every track.
        using var harness = new TrackListViewModelHarness();
        harness.Loudness.GetLoudness(Arg.Any<SourceId>(), Arg.Any<TrackId>()).Returns(Sample);

        // Act
        await harness.SeedAndOpenAlbumAsync(trackCount: 2);

        // Assert
        Assert.NotEmpty(harness.Vm.Tracks);
        Assert.All(harness.Vm.Tracks, t => Assert.Equal(Sample, t.Loudness));
    }

    [Fact]
    public async Task TrackLoudnessChangedEvent_updates_the_matching_row_in_place()
    {
        // Arrange — no measurement yet, so the rows open unanalysed.
        using var harness = new TrackListViewModelHarness();
        await harness.SeedAndOpenAlbumAsync(trackCount: 2);
        var row = harness.Vm.Tracks[0];
        Assert.Null(row.Loudness);

        // Act — a background scan finishes and publishes the measurement for this one track.
        harness.Bus.Publish(new TrackLoudnessChangedEvent(row.Track.SourceId, row.Track.Id, Sample));

        // Assert — the row (and its underlying track) reflect it without a reload.
        Assert.Equal(Sample, row.Loudness);
        Assert.Equal(Sample, row.Track.Loudness);
        Assert.Null(harness.Vm.Tracks[1].Loudness);
    }
}
