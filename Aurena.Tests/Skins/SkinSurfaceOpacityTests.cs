// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Aurena.Core.Skins;
using Aurena.Skins;
using Avalonia.Styling;

namespace Aurena.Tests.Skins;

public sealed class SkinSurfaceOpacityTests
{
    [Fact]
    public void A_per_variant_opacity_gives_each_variant_its_own_value()
    {
        var surface = ParseTabs("""{"light": 0.3, "dark": 0.5}""");

        Assert.Equal(0.3, SkinApplier.ResolveSurfaceOpacity(surface, ThemeVariant.Light));
        Assert.Equal(0.5, SkinApplier.ResolveSurfaceOpacity(surface, ThemeVariant.Dark));
    }

    [Fact]
    public void A_plain_number_opacity_applies_to_both_variants()
    {
        // Skins written before opacity was per variant use a single number; they must keep working.
        var surface = ParseTabs("0.6");

        Assert.Equal(0.6, SkinApplier.ResolveSurfaceOpacity(surface, ThemeVariant.Light));
        Assert.Equal(0.6, SkinApplier.ResolveSurfaceOpacity(surface, ThemeVariant.Dark));
    }

    [Fact]
    public void A_variant_left_out_is_fully_opaque()
    {
        var surface = ParseTabs("""{"dark": 0.5}""");

        Assert.Equal(1.0, SkinApplier.ResolveSurfaceOpacity(surface, ThemeVariant.Light));
    }

    [Fact]
    public void A_surface_without_opacity_is_fully_opaque()
    {
        var definition = JsonSerializer.Deserialize(
            """{"name":"S","surfaces":{"tabs":{"colour":{"dark":"#000000"}}}}""",
            SkinJsonContext.Default.SkinDefinition);

        Assert.Equal(1.0, SkinApplier.ResolveSurfaceOpacity(definition!.Surfaces!.Tabs!, ThemeVariant.Dark));
    }

    [Fact]
    public void An_out_of_range_opacity_is_clamped()
    {
        var surface = ParseTabs("""{"light": 1.4, "dark": -0.2}""");

        Assert.Equal(1.0, SkinApplier.ResolveSurfaceOpacity(surface, ThemeVariant.Light));
        Assert.Equal(0.0, SkinApplier.ResolveSurfaceOpacity(surface, ThemeVariant.Dark));
    }

    [Fact]
    public void A_non_numeric_opacity_is_a_malformed_manifest()
    {
        Assert.Throws<JsonException>(() => ParseTabs("\"half\""));
    }

    private static SkinSurface ParseTabs(string opacityJson)
    {
        var json = """{"name":"S","schemaVersion":1,"surfaces":{"tabs":{"opacity":""" + opacityJson + "}}}";
        return JsonSerializer.Deserialize(json, SkinJsonContext.Default.SkinDefinition)!.Surfaces!.Tabs!;
    }
}
