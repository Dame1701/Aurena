// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.MediaScan;
using Albums.Plugin.Metadata;
using TrackSidecar = Albums.Plugin.Metadata.TrackSidecar;

namespace Albums.Plugin.Tests;

// The scan's per-track precedence rules, tested without a file, a tag reader or a database.
public sealed class TrackMetadataTests
{
    private const string Path = "/music/Artist/Album/01 Song.flac";

    private static EmbeddedTags Tags(
        string title = "Tag Title", uint track = 3, uint disc = 2, string mbId = "mb-tag") =>
        EmbeddedTags.Empty with
        {
            Title = title,
            TrackNumber = track,
            DiscNumber = disc,
            MbRecordingId = mbId,
            Duration = TimeSpan.FromSeconds(200)
        };

    [Fact]
    public void Merge_WithoutASidecar_TakesEverythingFromTheTags()
    {
        var facts = TrackMetadata.Merge(Tags(), Path, null);

        Assert.Equal(new TrackFacts("Tag Title", 3, 2, TimeSpan.FromSeconds(200), "mb-tag"), facts);
    }

    [Fact]
    public void Merge_WithoutASidecarOrATagTitle_NamesTheTrackAfterItsFile()
    {
        var facts = TrackMetadata.Merge(Tags(title: ""), Path, null);

        Assert.Equal("01 Song", facts.Name);
    }

    [Fact]
    public void Merge_SidecarValuesOverrideTheTags()
    {
        var sidecar = new TrackSidecar
        {
            Title = "Sidecar Title", TrackNumber = 7, DiscNumber = 1, MbRecordingId = "mb-sidecar"
        };

        var facts = TrackMetadata.Merge(Tags(), Path, sidecar);

        Assert.Equal(new TrackFacts("Sidecar Title", 7, 1, TimeSpan.FromSeconds(200), "mb-sidecar"), facts);
    }

    [Fact]
    public void Merge_SidecarFieldsLeftBlankFallBackToTheTagsExceptTheName()
    {
        var facts = TrackMetadata.Merge(Tags(), Path, new TrackSidecar());

        Assert.Null(facts.Name);
        Assert.Equal(3, facts.Index);
        Assert.Equal(2, facts.DiscNumber);
        Assert.Equal("mb-tag", facts.MbRecordingId);
    }

    [Fact]
    public void Merge_WhenTheTagsCouldNotBeRead_UsesOnlyTheSidecar()
    {
        var facts = TrackMetadata.Merge(null, Path, new TrackSidecar { Title = "Kept", TrackNumber = 4 });

        Assert.Equal(new TrackFacts("Kept", 4, 0, TimeSpan.Zero, null), facts);
    }

    [Fact]
    public void BaselineSidecar_DefaultsTheDiscToOne()
    {
        var sidecar = TrackMetadata.BaselineSidecar(Tags(disc: 0), Path);

        Assert.Equal(1u, sidecar.DiscNumber);
        Assert.Equal("Tag Title", sidecar.Title);
        Assert.Equal("mb-tag", sidecar.MbRecordingId);
    }

    [Fact]
    public void HasAnyTag_IsFalseForAFileWithNothingButAName_AndTrueOnceItCarriesAnyTag()
    {
        Assert.False(TrackMetadata.HasAnyTag(EmbeddedTags.Empty, ""));
        Assert.True(TrackMetadata.HasAnyTag(EmbeddedTags.Empty with { Year = 1999 }, ""));
    }
}
