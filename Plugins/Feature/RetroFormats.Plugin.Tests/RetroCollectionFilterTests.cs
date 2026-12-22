// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.Platforms;
using Aurena.Extensibility;
using RetroFormats.Plugin.Badges;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Library;

namespace RetroFormats.Plugin.Tests;

// Opening a collection while the grid's badge filter is active should show only the subsongs the filter admits
// — matching the tile counts. These prove the narrowing the detail list applies: OR within a facet, AND across
// facets (the same BadgeFilter the grid uses), and an untouched collection when nothing is selected.
public sealed class RetroCollectionFilterTests
{
    [Fact]
    public void An_empty_filter_returns_the_same_collection_untouched()
    {
        var collection = Collection(
            Track("tune.sid", ComputerPlatform.C64),
            Track("chip.ay", ComputerPlatform.ZxSpectrum));

        var result = RetroCollectionFilter.Apply(collection, BadgeFilter.Empty);

        Assert.Same(collection, result);
    }

    [Fact]
    public void A_platform_filter_keeps_only_subsongs_on_that_machine()
    {
        var spectrum = Track("chip.ay", ComputerPlatform.ZxSpectrum);
        var collection = Collection(
            Track("tune.sid", ComputerPlatform.C64),
            spectrum);

        var result = RetroCollectionFilter.Apply(collection, Filter(RetroBadges.Platform(ComputerPlatform.ZxSpectrum)!));

        var kept = Assert.Single(result.Tracks);
        Assert.Same(spectrum, kept);
    }

    [Fact]
    public void A_format_filter_keeps_only_subsongs_of_that_format()
    {
        var sid = Track("tune.sid", ComputerPlatform.C64);
        var collection = Collection(
            sid,
            Track("chip.ay", ComputerPlatform.ZxSpectrum));

        var result = RetroCollectionFilter.Apply(collection, Filter(RetroBadges.FromExtension("sid")));

        var kept = Assert.Single(result.Tracks);
        Assert.Same(sid, kept);
    }

    [Fact]
    public void Selections_in_two_facets_must_both_be_satisfied()
    {
        // Filtering "AY" AND "Spectrum" keeps only the AY subsong that is also a Spectrum tune — the C64 AY
        // subsong fails the platform facet, the Spectrum SID subsong fails the format facet.
        var spectrumAy = Track("chip.ay", ComputerPlatform.ZxSpectrum);
        var collection = Collection(
            spectrumAy,
            Track("other.ay", ComputerPlatform.C64),
            Track("tune.sid", ComputerPlatform.ZxSpectrum));

        var result = RetroCollectionFilter.Apply(
            collection,
            Filter(RetroBadges.FromExtension("ay"), RetroBadges.Platform(ComputerPlatform.ZxSpectrum)!));

        var kept = Assert.Single(result.Tracks);
        Assert.Same(spectrumAy, kept);
    }

    [Fact]
    public void A_collection_the_filter_excludes_is_returned_untouched()
    {
        // Opened from outside the filtered grid — a global-search hit while an Amstrad chip is held. The grid's
        // selection excludes this collection altogether, so it has no say over which subsongs show: the
        // collection opens in full rather than as an empty list.
        var collection = Collection(
            Track("tune.sid", ComputerPlatform.C64),
            Track("other.sid", ComputerPlatform.C64));

        var result = RetroCollectionFilter.Apply(
            collection, Filter(RetroBadges.Platform(ComputerPlatform.AmstradCpc)!));

        Assert.Same(collection, result);
    }

    [Fact]
    public void A_collection_the_filter_admits_is_still_narrowed()
    {
        // The other side of the same rule: a collection the grid does show is narrowed as before, so opening a
        // visible tile still lists only the matching subsongs.
        var amstrad = Track("chip.ay", ComputerPlatform.AmstradCpc);
        var collection = Collection(
            Track("tune.sid", ComputerPlatform.C64),
            amstrad);

        var result = RetroCollectionFilter.Apply(
            collection, Filter(RetroBadges.Platform(ComputerPlatform.AmstradCpc)!));

        var kept = Assert.Single(result.Tracks);
        Assert.Same(amstrad, kept);
    }

    private static BadgeFilter Filter(params MediaBadge[] badges)
        => new()
        {
            Selected = badges.ToImmutableArray()
        };

    private static RetroCollection Collection(params RetroTrack[] tracks)
        => new()
        {
            Name = "Disk",
            Tracks = tracks.ToList()
        };

    private static RetroTrack Track(string fileName, ComputerPlatform platform)
        => new(fileName)
        {
            Platform = platform,
            SubsongIndex = 0
        };
}