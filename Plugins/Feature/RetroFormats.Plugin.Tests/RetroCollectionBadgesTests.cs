// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using System.Linq;
using Aurena.Core.Platforms;
using Aurena.Core.TypedIds;
using Aurena.Extensibility;
using RetroFormats.Plugin.Badges;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Tests;

// The grid's filter facets are built from a summary's machines and formats. These prove the mapping: every
// machine becomes a Platform badge and every format a FileFormat badge, the Unknown machine (which has no
// badge) drops out, and a beeper format maps to the beeper badge rather than AY.
public sealed class RetroCollectionBadgesTests
{
    [Fact]
    public void Maps_each_machine_to_a_platform_badge_and_each_format_to_a_format_badge()
    {
        var summary = Summary(
            platforms: [ComputerPlatform.C64, ComputerPlatform.ZxSpectrum],
            formats: ["SID", "AY"]);

        var badges = RetroCollectionBadges.For(summary).ToList();

        Assert.Equal(2, badges.Count(badge => badge.Category == BadgeCategory.Platform));
        Assert.Equal(2, badges.Count(badge => badge.Category == BadgeCategory.FileFormat));
        Assert.Contains(badges, badge => badge is { Category: BadgeCategory.FileFormat, Key: "sid" });
    }

    [Fact]
    public void Drops_the_unknown_machine_which_has_no_platform_badge()
    {
        var summary = Summary(platforms: [ComputerPlatform.Unknown], formats: ["SID"]);

        var badges = RetroCollectionBadges.For(summary).ToList();

        Assert.DoesNotContain(badges, badge => badge.Category == BadgeCategory.Platform);
        Assert.Contains(badges, badge => badge.Category == BadgeCategory.FileFormat);
    }

    [Fact]
    public void A_beeper_format_maps_to_the_beeper_badge_not_ay()
    {
        var summary = Summary(platforms: [ComputerPlatform.ZxSpectrum], formats: ["BEEPER"]);

        var formatBadge = Assert.Single(
            RetroCollectionBadges.For(summary), badge => badge.Category == BadgeCategory.FileFormat);

        Assert.Equal("beeper", formatBadge.Key);
    }

    // Co-refinement (a machine selection narrowing the available formats and vice versa) is the shared
    // BadgeFacetGroups policy, exercised in BadgeFacetGroupsTests. Here we only prove the summary→badges
    // mapping those items are built from.

    private static RetroCollectionSummary Summary(
        ImmutableArray<ComputerPlatform> platforms, ImmutableArray<string> formats)
        => new(
            RetroCollectionId.Generate(), "Disk", null, null, null, "Disk", null, TrackCount: 0,
            platforms, formats);
}
