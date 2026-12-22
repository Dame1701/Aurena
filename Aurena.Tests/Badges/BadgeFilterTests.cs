// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Extensibility;

namespace Aurena.Tests.Badges;

// BadgeFilter narrows a track list with standard facet semantics: OR within a category, AND across
// categories, and an empty filter matches everything. These pin that logic, since both the global-search
// results and the album/retro track lists narrow through it.
public sealed class BadgeFilterTests
{
    private static MediaBadge Format(string key) => new()
    {
        Key = key,
        Label = key.ToUpperInvariant(),
        Category = BadgeCategory.FileFormat
    };
    private static MediaBadge Platform(string key) => new()
    {
        Key = key,
        Label = key.ToUpperInvariant(),
        Category = BadgeCategory.Platform
    };

    private static BadgeFilter Filter(params MediaBadge[] selected)
        => new()
        {
            Selected = [.. selected]
        };

    [Fact]
    public void Empty_filter_matches_anything()
    {
        Assert.True(BadgeFilter.Empty.Matches(Format("flac")));
        Assert.True(BadgeFilter.Empty.Matches());
    }

    [Fact]
    public void Within_a_category_selections_are_ORed()
    {
        var filter = Filter(Format("flac"), Format("mp3"));

        Assert.True(filter.Matches(Format("flac")));
        Assert.True(filter.Matches(Format("mp3")));
        Assert.False(filter.Matches(Format("wav")));
    }

    [Fact]
    public void Across_categories_selections_are_ANDed()
    {
        var filter = Filter(Format("ay"), Platform("zxspectrum"));

        // Needs both the format AND the platform.
        Assert.True(filter.Matches(Format("ay"), Platform("zxspectrum")));
        Assert.False(filter.Matches(Format("ay")));
        Assert.False(filter.Matches(Format("ay"), Platform("amstradcpc")));
    }

    [Fact]
    public void A_track_missing_a_selected_categorys_badge_is_excluded()
    {
        // An album track (format only, no platform) is excluded the moment a platform is selected.
        var filter = Filter(Platform("zxspectrum"));

        Assert.False(filter.Matches(Format("flac")));
    }

    [Fact]
    public void Null_badges_are_ignored()
    {
        var filter = Filter(Format("sid"));

        Assert.True(filter.Matches(Format("sid"), null));
        Assert.False(filter.Matches((MediaBadge?)null));
    }
}