// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Models;
using Albums.Plugin.Metadata;
using Albums.Plugin.Tools.MergeAlbum;
using Aurena.Core.TypedIds;
using NSubstitute;

namespace Albums.Plugin.Tests;

// The merge dialog opens pre-filled from MergePlanBuilder: the source album's tracks keep their own disc
// numbers, and each album merged into it follows on from the last source disc.
public sealed class MergePlanBuilderTests
{
    private readonly MergePlanBuilder _builder = new(Substitute.For<ISidecarService>());

    [Fact]
    public async Task Build_SourceTracksKeepTheirOwnDiscNumbers()
    {
        // Arrange
        var source = TestData.Album("Source", TestData.Track("01.flac", 1, disc: 1), TestData.Track("02.flac", 1, disc: 2));

        // Act
        var plan = await _builder.BuildAsync(source, [], TestData.NoPools);

        // Assert
        Assert.NotNull(plan);
        var discs = plan.Items.OfType<MergeTrackViewModel>().Select(t => t.DiscNumber).ToList();
        Assert.Equal<decimal?>([1, 2], discs);
    }

    [Fact]
    public async Task Build_AlbumsMergedIn_FollowOnAfterTheLastSourceDisc()
    {
        // Arrange
        var source = TestData.Album("Source", TestData.Track("01.flac", 1, disc: 1), TestData.Track("02.flac", 1, disc: 2));
        var target = TestData.Album("Target", TestData.Track("bonus.flac", 1, disc: 1));

        // Act
        var plan = await _builder.BuildAsync(source, [target], TestData.NoPools);

        // Assert
        Assert.NotNull(plan);
        var addedTrack = Assert.Single(plan.Items.OfType<MergeTrackViewModel>(), t => !t.IsFromSource);
        Assert.Equal(3m, addedTrack.DiscNumber);
    }

    [Fact]
    public async Task Build_WhenSourceIsSingleDisc_AlbumsMergedInStartAtDiscTwo()
    {
        // Arrange
        var source = TestData.Album("Source", TestData.Track("01.flac", 1, disc: 1));
        var target = TestData.Album("Target", TestData.Track("bonus.flac", 1, disc: 1));

        // Act
        var plan = await _builder.BuildAsync(source, [target], TestData.NoPools);

        // Assert
        Assert.NotNull(plan);
        var addedTrack = Assert.Single(plan.Items.OfType<MergeTrackViewModel>(), t => !t.IsFromSource);
        Assert.Equal(2m, addedTrack.DiscNumber);
    }

    private static class TestData
    {
        public static readonly IReadOnlyDictionary<MediaPoolId, string> NoPools = new Dictionary<MediaPoolId, string>();

        public static Album Album(string name, params AlbumTrack[] tracks)
        {
            var album = new Album(name, "Artist", 2000);
            album.Tracks.AddRange(tracks);
            return album;
        }

        public static AlbumTrack Track(string filePath, int index, int disc)
            => new($"/music/{filePath}")
            {
                Name = filePath,
                Index = index,
                DiscNumber = disc
            };
    }
}
