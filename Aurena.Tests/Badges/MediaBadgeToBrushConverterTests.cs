// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Extensibility;
using Aurena.UI.ValueConverters;

namespace Aurena.Tests.Badges;

// Each badge maps to a fixed palette colour from its stable Key, so a given file type / platform reads in the
// same colour everywhere and across runs. The colours themselves live in the theme palette; these pin the
// key→resource mapping: same key ⇒ same swatch, the everyday formats are distinct, and only the Key drives it
// (not the display Label / Category).
public sealed class MediaBadgeToBrushConverterTests
{
    private static MediaBadge Badge(string key, BadgeCategory category = BadgeCategory.FileFormat)
        => new()
        {
            Key = key,
            Label = key.ToUpperInvariant(),
            Category = category
        };

    [Fact]
    public void The_same_key_always_maps_to_the_same_swatch()
        => Assert.Equal(
            MediaBadgeToBrushConverter.ResourceKeyFor(Badge("flac")),
            MediaBadgeToBrushConverter.ResourceKeyFor(Badge("flac")));

    [Fact]
    public void Every_resolved_key_is_a_real_palette_resource()
    {
        // A curated pick that named a missing resource would silently fall back to no brush — guard the keys.
        foreach (var key in new[]
                 {
                     "flac",
                     "mp3",
                     "sid",
                     "ay",
                     "beeper",
                     "zxspectrum",
                     "c64",
                     "album",
                     "aiff",
                     "aif",
                     "wv",
                     "ape",
                     "mpc",
                     "mpp",
                     "tta",
                     "mp4",
                     "unknownxyz"
                 })
        {
            Assert.StartsWith("AurenaBadge", MediaBadgeToBrushConverter.ResourceKeyFor(Badge(key)));
        }
    }

    [Fact]
    public void The_swatch_depends_only_on_the_key_not_the_label_or_category()
    {
        var asFormat = MediaBadgeToBrushConverter.ResourceKeyFor(Badge("sid"));
        var asPlatform = MediaBadgeToBrushConverter.ResourceKeyFor(
            new MediaBadge
            {
                Key = "sid",
                Label = "Different",
                Category = BadgeCategory.Platform
            });

        Assert.Equal(asFormat, asPlatform);
    }

    // A shared hue means a shared format: the alias extensions of one format are the same format, and the
    // palette's 14 hues cannot give each its own anyway — so the reuse is made deliberate rather than left
    // to the hash, which would colour .aif unlike .aiff.
    [Theory]
    [InlineData("aiff", "aif")]
    [InlineData("mpc", "mpp")]
    [InlineData("m4a", "mp4")]
    public void An_alias_extension_reads_in_its_formats_colour(string format, string alias)
    {
        // Arrange & Act
        var formatSwatch = MediaBadgeToBrushConverter.ResourceKeyFor(Badge(format));
        var aliasSwatch = MediaBadgeToBrushConverter.ResourceKeyFor(Badge(alias));

        // Assert
        Assert.Equal(formatSwatch, aliasSwatch);
    }

    [Fact]
    public void Distinct_common_formats_get_distinct_swatches()
    {
        var keys = new[]
        {
            "mp3",
            "flac",
            "sid",
            "ay"
        }.Select(k => MediaBadgeToBrushConverter.ResourceKeyFor(Badge(k))).ToList();

        Assert.Equal(keys.Count, keys.Distinct().Count());
    }
}