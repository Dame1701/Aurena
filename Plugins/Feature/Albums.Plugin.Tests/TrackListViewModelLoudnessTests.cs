// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Tracks;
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
    private static readonly SourceId RetroSource = (SourceId)new Guid("f347d0d8-7034-46fd-ac2d-4ffb6018df56");

    private static readonly Loudness Sample = new(
        -6.5,
        -4.2,
        0.98,
        1.01,
        -11.5,
        -18.0,
        LoudnessOrigin.DeepAnalysis);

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
    public async Task TrackLoudnessMeasuredEvent_lights_the_matching_row_before_its_album_commits()
    {
        // An album commits as a unit (its gain needs every track), so no value — and no
        // TrackLoudnessChangedEvent — arrives until the whole album is done. The per-track measured signal
        // is what fills the rows in as the run works through them.
        using var harness = new TrackListViewModelHarness();
        var album = await harness.SeedAndOpenAlbumAsync(trackCount: 3);
        var second = harness.Vm.Tracks[1];

        harness.Bus.PublishSync(new TrackLoudnessMeasuredEvent(AlbumFacetMapper.Source, second.Track.Id));

        Assert.True(second.LoudnessMeasured);
        Assert.All(
            harness.Vm.Tracks.Where(t => t.Track.Id != second.Track.Id),
            t => Assert.False(t.LoudnessMeasured));
        // Still nothing stored — the row is lit, not measured-and-committed.
        Assert.Null(second.Loudness);
    }

    [Fact]
    public async Task TrackLoudnessMeasuredEvent_for_another_plugins_source_is_ignored()
    {
        // A retro subsong being measured must not light an album row that happens to share an id.
        using var harness = new TrackListViewModelHarness();
        await harness.SeedAndOpenAlbumAsync(trackCount: 2);
        var first = harness.Vm.Tracks[0];

        harness.Bus.PublishSync(new TrackLoudnessMeasuredEvent(RetroSource, first.Track.Id));

        Assert.False(first.LoudnessMeasured);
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