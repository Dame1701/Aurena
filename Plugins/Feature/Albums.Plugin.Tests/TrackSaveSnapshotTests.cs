// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Tracks;
using TrackEntity = Albums.Plugin.Data.Models.AlbumTrack;
using TrackSidecar = Albums.Plugin.Metadata.TrackSidecar;

namespace Albums.Plugin.Tests;

// The save's snapshot of the editor's rows: the parsing and fall-back rules that turn typed text into the
// values the database and the sidecars are written with.
public class TrackSaveSnapshotTests
{

    [Fact]
    public void FromTracks_CarriesEditedFields()
    {
        // Arrange
        var vm = Track("song", 3, 2);
        vm.Edit.Name = "Renamed";
        vm.Edit.Index = "5";
        vm.Edit.DiscNumber = "2";

        // Act
        var snapshot = TrackSaveSnapshot.FromTracks([vm]).Single();

        // Assert
        Assert.Equal("Renamed", snapshot.EditName);
        Assert.Equal(5, snapshot.Index);
        Assert.Equal(2, snapshot.DiscNumber);
    }

    [Fact]
    public void FromTracks_NonNumericDiscNumber_FallsBackToTrackDiscNumber()
    {
        // Arrange
        var vm = Track("song", disc: 4);
        vm.Edit.DiscNumber = string.Empty; // non-numeric, so the snapshot keeps the model's disc

        // Act
        var snapshot = TrackSaveSnapshot.FromTracks([vm]).Single();

        // Assert
        Assert.Equal(4, snapshot.DiscNumber);
    }

    [Theory]
    [InlineData("")]
    [InlineData("A-side")]
    public void FromTracks_UnusableIndex_FallsBackToTrackIndex(string edited)
    {
        // Arrange — one fallback for every consumer: the snapshot, and so the DB and sidecar, keep the held index.
        var vm = Track("song", 4);
        vm.Edit.Index = edited;

        // Act
        var snapshot = TrackSaveSnapshot.FromTracks([vm]).Single();

        // Assert
        Assert.Equal(4, snapshot.Index);
    }

    [Fact]
    public void FromTracks_PrefersProposedSidecarOverOriginal()
    {
        // Arrange
        var vm = Track("song");
        vm.OriginalSidecar = new TrackSidecar
        {
            Title = "original"
        };
        vm.ProposedSidecar = new TrackSidecar
        {
            Title = "proposed"
        };

        // Act
        var snapshot = TrackSaveSnapshot.FromTracks([vm]).Single();

        // Assert
        Assert.Equal("proposed", snapshot.Sidecar!.Title);
    }


    private static TrackViewModel Track(string name, int index = 1, int disc = 1, string path = "/pool/song.flac")
        => new(new TrackEntity(path)
        {
            Name = name,
            Index = index,
            DiscNumber = disc
        });
}
