// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.MediaScan;
using Albums.Plugin.Metadata;

namespace Albums.Plugin.Tests;

// The album baseline votes on what the tracks' tags agree on; no audio files are needed to test the vote.
public sealed class AlbumSidecarBaselineTests
{
    private static EmbeddedTags Track(string album = "", string artist = "", uint year = 0, params string[] genres) =>
        EmbeddedTags.Empty with { Album = album, Artist = artist, Year = year, Genres = genres };

    [Fact]
    public void From_TakesTheMajorityOfEachField()
    {
        var sidecar = AlbumSidecarBaseline.From(
            [
                Track("Real Album", "Real Artist", 1999),
                Track("real album", "Real Artist", 1999),
                Track("Odd One", "Someone Else", 2005)
            ],
            "Folder", "Parent");

        Assert.Equal("Real Album", sidecar.ReleaseName);
        Assert.Equal("Real Artist", sidecar.ArtistName);
        Assert.Equal("1999", sidecar.ReleaseDate);
        Assert.Equal("1999", sidecar.OriginalReleaseDate);
    }

    [Fact]
    public void From_FallsBackToTheFolderAndItsParentWhenTheTagsSayNothing()
    {
        var sidecar = AlbumSidecarBaseline.From([Track(), Track()], "Folder", "Parent");

        Assert.Equal("Folder", sidecar.ReleaseName);
        Assert.Equal("Parent", sidecar.ArtistName);
        Assert.Equal(string.Empty, sidecar.ReleaseDate);
    }

    [Fact]
    public void From_RanksGenresByHowManyTracksCarryThem()
    {
        var sidecar = AlbumSidecarBaseline.From(
            [
                Track(genres: ["Rock", "Pop"]),
                Track(genres: ["pop"]),
                Track(genres: ["Pop", "Jazz"])
            ],
            "Folder", "Parent");

        Assert.Equal(["Pop", "Rock", "Jazz"], sidecar.Genres);
    }
}
