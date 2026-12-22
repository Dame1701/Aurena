// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Common;
using Avalonia.Media;
using Avalonia.Styling;

namespace Aurena.Tests.UI;

// The accent is applied by recolouring the registered brush in place rather than replacing it, so that
// DynamicResource consumers repaint without a restart. The bars' gradient is a *snapshot* of that colour,
// so nothing about the resource changes identity when the accent moves — a cache keyed on the theme
// variant alone therefore never invalidates, and the bars stay frozen at whatever accent was live when
// the control first rendered. That was invisible in the equaliser, whose meter is rebuilt each time the
// editor opens, and permanent in the transport, whose meter lives as long as the window.
public sealed class VuBarFillCacheTests
{
    private static readonly Color Red = Color.Parse("#DC2637");
    private static readonly Color Blue = Color.Parse("#54A9FF");

    [Fact]
    public void ChangingTheAccent_WithinOneThemeVariant_RebuildsTheGradient()
    {
        var cache = new VuBarFillCache();

        cache.Refresh(ThemeVariant.Dark, Red);
        var fromRed = StopColours(cache.Fill);

        var rebuilt = cache.Refresh(ThemeVariant.Dark, Blue);
        var fromBlue = StopColours(cache.Fill);

        Assert.True(rebuilt, "an accent change must invalidate the cached gradient");
        Assert.NotEqual(fromRed, fromBlue);
    }

    [Fact]
    public void ChangingTheAccent_CarriesThroughToEveryStop()
    {
        var cache = new VuBarFillCache();

        cache.Refresh(ThemeVariant.Dark, Blue);

        // Top stop lightened 28% toward white, middle the accent itself, bottom darkened 38% toward black
        // (the blend truncates rather than rounds, so 84 + 171 × 0.28 = 131.88 lands on 131).
        Assert.Equal(
            [Color.Parse("#83C1FF"), Blue, Color.Parse("#34689E")],
            StopColours(cache.Fill));
    }

    [Fact]
    public void AnUnchangedAccentAndVariant_ReusesTheCachedGradient()
    {
        // The cache exists because rebuilding per frame cost hundreds of short-lived objects a second on
        // the UI thread; invalidating on the accent must not cost that back.
        var cache = new VuBarFillCache();

        cache.Refresh(ThemeVariant.Dark, Red);
        var first = cache.Fill;

        var rebuilt = cache.Refresh(ThemeVariant.Dark, Red);

        Assert.False(rebuilt);
        Assert.Same(first, cache.Fill);
    }

    [Fact]
    public void ChangingTheThemeVariant_RebuildsTheGradient()
    {
        // Semi registers a distinct brush instance per variant, so a variant change must still rebuild
        // even when the accent colour happens to be identical.
        var cache = new VuBarFillCache();

        cache.Refresh(ThemeVariant.Dark, Red);

        Assert.True(cache.Refresh(ThemeVariant.Light, Red));
    }

    private static Color[] StopColours(IBrush? brush)
    {
        var gradient = Assert.IsAssignableFrom<IGradientBrush>(brush);
        return gradient.GradientStops.Select(s => s.Color).ToArray();
    }
}
