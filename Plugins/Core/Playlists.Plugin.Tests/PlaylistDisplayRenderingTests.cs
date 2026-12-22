// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using Aurena.Testing;
using NSubstitute;
using Playlists.Plugin.Data.Models;
using Playlists.Plugin.Editor;

namespace Playlists.Plugin.Tests;

// Proves the display path reads straight from a PlaylistTrack's denormalised columns — no ITrackSource,
// no resolution. This is the property that lets the list/editor/remote render a playlist at zero query cost.
public sealed class PlaylistDisplayRenderingTests
{
    private static PlaylistTrack DescribedRow(int trackNumber = 7)
        => new(SharedTestData.Source, TrackId.Generate().ToString())
        {
            Index = 2,
            Name = "War Pigs",
            ArtistName = "Black Sabbath",
            AlbumName = "Paranoid",
            DurationTicks = TimeSpan.FromMinutes(7).Ticks,
            TrackNumber = trackNumber
        };

    [Fact]
    public void TrackItemViewModel_renders_entirely_from_columns()
    {
        var vm = new TrackItemViewModel(PlaylistTrackSnapshot.From(DescribedRow()), _ => { });

        Assert.Equal("War Pigs", vm.Name);
        Assert.Equal("Black Sabbath", vm.ArtistName);
        Assert.Equal("Paranoid", vm.AlbumName);
        Assert.Equal("Black Sabbath — Paranoid", vm.Subtitle);
        Assert.Equal(TimeSpan.FromMinutes(7), vm.Duration);
        Assert.Equal(3, vm.Position); // playlist position (Index 2, 1-based)
    }

    [Fact]
    public void RowTrack_projects_columns_as_an_IDescribedTrack()
    {
        var row = DescribedRow();

        var track = row.RowTrack;

        Assert.IsAssignableFrom<IDescribedTrack>(track);
        Assert.Equal(row.TrackId, track.Id.ToString());
        Assert.Equal("War Pigs", track.Name);
        Assert.Equal("Paranoid", track.AlbumName);
        Assert.Equal(7, track.Index); // album track number
        Assert.Equal(string.Empty, track.FilePath); // not resolved until playback
    }

    [Fact]
    public void Describing_captures_display_facts_but_not_the_filepath()
    {
        var resolved = TestData.ResolvedTrack();

        var row = PlaylistTrack.Describing(resolved);

        Assert.Equal(resolved.Id.ToString(), row.TrackId);
        Assert.Equal("War Pigs", row.Name);
        Assert.Equal("Black Sabbath", row.ArtistName);
        Assert.Equal("Paranoid", row.AlbumName);
        Assert.Equal(4, row.TrackNumber);
        // The path is deliberately not captured: an album track's in-memory path is pool-relative and the
        // row can't resolve it, so playback resolves it lazily through the owning source instead.
        Assert.Equal(string.Empty, row.RowTrack.FilePath);
    }

    private static class TestData
    {
        // A fully resolved album track — the kind PlaylistTrack.Describing() snapshots into a row's columns.
        public static IDescribedTrack ResolvedTrack()
        {
            var track = Substitute.For<IDescribedTrack>();
            track.Id.Returns(TrackId.Generate());
            track.SourceId.Returns(SharedTestData.Source);
            track.Name.Returns("War Pigs");
            track.Index.Returns(4);
            track.DiscNumber.Returns(1);
            track.Duration.Returns(TimeSpan.FromMinutes(7));
            track.FilePath.Returns("/music/war-pigs.flac");
            track.SubsongIndex.Returns(0);
            track.AlbumName.Returns("Paranoid");
            track.ArtistName.Returns("Black Sabbath");
            return track;
        }
    }
}