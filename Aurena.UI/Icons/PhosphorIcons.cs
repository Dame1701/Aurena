// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Concurrent;
using Avalonia.Media;
using IconPacks.Avalonia.Core;
using IconPacks.Avalonia.PhosphorIcons;

namespace Aurena.UI.Icons;

// Resolves a Phosphor icon kind to a filled Geometry so it can flow through AppIcon's existing
// Geometry rendering path (Stretch.Uniform handles Phosphor's 256x256 viewBox), exactly like
// GeometryIcons. The kind -> SVG-path-string lookup comes from the vendored IconPacks data
// (PackIconDataFactory loads Resources/Icons.json once, lazily); we parse the path to Geometry and
// cache it per kind. Weight is applied by name (FloppyDisk + Thin -> FloppyDiskThin), so callers
// pass a weight-agnostic base glyph and AppIcon picks the weight (per-Size styles in Themes/Controls/AppIcon.axaml).
public static class PhosphorIcons
{
    // Every Phosphor glyph is authored on a 256x256 viewBox. Parsed path geometry only carries the
    // tight ink bounds, so callers that need a constant scale across glyphs of differing ink width
    // (e.g. the volume button swapping SpeakerNone/Low/High) size against this canvas instead.
    public const double DesignCanvas = 256;

    private static readonly ConcurrentDictionary<PackIconPhosphorIconsKind, Geometry> Cache = new();

    private static readonly (PhosphorWeight Weight, string Suffix)[] Suffixes =
    {
        (PhosphorWeight.Thin, "Thin"),
        (PhosphorWeight.Light, "Light"),
        (PhosphorWeight.Bold, "Bold"),
        (PhosphorWeight.Fill, "Fill")
        // Regular has no suffix; Inherit is resolved to a concrete weight before reaching here.
    };

    public static Geometry Geometry(PackIconPhosphorIconsKind kind)
    {
        return Cache.GetOrAdd(kind, static k =>
        {
            var data = PackIconDataFactory<PackIconPhosphorIconsKind>.DataIndex.Value;
            if (!data.TryGetValue(k, out var path) || string.IsNullOrEmpty(path))
            {
                return new PathGeometry();
            }

            // "F1" forces the non-zero fill rule SVG uses; Phosphor's outline weights (Thin/Light)
            // draw a hole as a reverse-wound sub-path, which only renders correctly non-zero.
            return Avalonia.Media.Geometry.Parse("F1 " + path);
        });
    }

    // Re-weights a glyph: strips any weight suffix off the given kind to get the base name, then
    // re-applies the requested weight. Falls back to the base glyph (or the original) if the
    // weighted variant doesn't exist.
    public static PackIconPhosphorIconsKind WithWeight(PackIconPhosphorIconsKind kind, PhosphorWeight weight)
    {
        var baseName = BaseName(kind);

        var suffix = weight switch
        {
            PhosphorWeight.Thin => "Thin",
            PhosphorWeight.Light => "Light",
            PhosphorWeight.Bold => "Bold",
            PhosphorWeight.Fill => "Fill",
            _ => string.Empty // Regular / unexpected -> base glyph
        };

        if (Enum.TryParse<PackIconPhosphorIconsKind>(baseName + suffix, out var weighted))
        {
            return weighted;
        }

        return Enum.TryParse<PackIconPhosphorIconsKind>(baseName, out var regular) ? regular : kind;
    }

    private static string BaseName(PackIconPhosphorIconsKind kind)
    {
        var name = kind.ToString();
        foreach (var (_, suffix) in Suffixes)
        {
            // Only strip when the remainder is itself a real (Regular) glyph, so we never mangle a
            // base name that legitimately ends in a weight word.
            if (name.Length > suffix.Length
                && name.EndsWith(suffix, StringComparison.Ordinal)
                && Enum.TryParse<PackIconPhosphorIconsKind>(name[..^suffix.Length], out _))
            {
                return name[..^suffix.Length];
            }
        }

        return name;
    }
}
