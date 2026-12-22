// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Extensibility;

namespace Aurena.Tests.Badges;

// BadgeRegistry aggregates every plugin's IBadgeCatalogContributor into one keyed catalogue and resolves a
// file's badge by extension. These pin aggregation, per-facet queries, key lookup, the extension resolver
// (across the shapes a caller passes — full path, dotted, or bare) and its fallback for an unknown format.
public sealed class BadgeRegistryTests
{

    private static MediaBadge Format(string key)
        => new()
        {
            Key = key,
            Label = key.ToUpperInvariant(),
            Category = BadgeCategory.FileFormat
        };

    private static MediaBadge Platform(string key, string label)
        => new()
        {
            Key = key,
            Label = label,
            Category = BadgeCategory.Platform
        };

    private static MediaBadge Kind(string key, string label)
        => new()
        {
            Key = key,
            Label = label,
            Category = BadgeCategory.Kind
        };

    private static BadgeRegistry Registry(params IBadgeCatalogContributor[] contributors)
        => new(contributors);

    [Fact]
    public void All_aggregates_every_contributors_badges()
    {
        var registry = Registry(
            new FakeContributor([Format("mp3"), Format("flac"), Kind("album", "Album")]),
            new FakeContributor([Format("sid"), Platform("spectrum", "Spectrum"), Kind("retro", "Retro")]));

        Assert.Equal(
            ["album", "flac", "mp3", "retro", "sid", "spectrum"],
            registry.All.Select(badge => badge.Key).OrderBy(key => key));
    }

    [Fact]
    public void InCategory_returns_only_that_facet()
    {
        var registry = Registry(
            new FakeContributor([Format("mp3"), Platform("c64", "C64"), Kind("album", "Album")]));

        Assert.Equal(["c64"], registry.InCategory(BadgeCategory.Platform).Select(badge => badge.Key));
    }

    [Fact]
    public void TryGet_finds_a_registered_badge_and_misses_an_unknown_one()
    {
        var registry = Registry(new FakeContributor([Format("flac")]));

        Assert.True(registry.TryGet("flac", out var found));
        Assert.Equal("FLAC", found.Label);
        Assert.False(registry.TryGet("nope", out _));
    }

    [Theory]
    [InlineData("/music/song.flac")]
    [InlineData("song.FLAC")]
    [InlineData(".flac")]
    [InlineData("flac")]
    public void ForFileExtension_resolves_a_registered_format_from_any_extension_shape(string input)
    {
        var registry = Registry(new FakeContributor([Format("flac")]));

        var badge = registry.ForFileExtension(input);

        Assert.Equal("flac", badge.Key);
        Assert.Equal("FLAC", badge.Label);
        Assert.Equal(BadgeCategory.FileFormat, badge.Category);
    }

    [Fact]
    public void ForFileExtension_falls_back_to_an_uppercased_label_for_an_unknown_format()
    {
        var registry = Registry();

        var badge = registry.ForFileExtension("/music/track.opus");

        Assert.Equal("opus", badge.Key);
        Assert.Equal("OPUS", badge.Label);
        Assert.Equal(BadgeCategory.FileFormat, badge.Category);
    }

    [Fact]
    public void ForFileExtension_ignores_a_same_keyed_badge_from_another_facet()
    {
        // A Kind badge keyed "wav" must not masquerade as the WAV file format — the resolver only returns a
        // FileFormat match, else its fallback.
        var registry = Registry(new FakeContributor([Kind("wav", "Not a format")]));

        var badge = registry.ForFileExtension("clip.wav");

        Assert.Equal(BadgeCategory.FileFormat, badge.Category);
        Assert.Equal("WAV", badge.Label);
    }

    [Fact]
    public void Duplicate_keys_collapse_to_one_entry()
    {
        var registry = Registry(
            new FakeContributor([Format("flac")]),
            new FakeContributor([Format("flac")]));

        Assert.Single(registry.All);
    }

    private sealed record FakeContributor(IReadOnlyList<MediaBadge> KnownBadges) : IBadgeCatalogContributor;
}