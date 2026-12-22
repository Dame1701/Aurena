// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.ComponentModel;
using Avalonia.Media;
using IconPacks.Avalonia.PhosphorIcons;
using Material.Icons;

namespace Aurena.UI.Icons;

[TypeConverter(typeof(IconDescriptorTypeConverter))]
public readonly struct IconDescriptor
{
    private IconDescriptor(MaterialIconKind kind)
    {
        MaterialIconKind = kind;
        Geometry = null;
        PhosphorKind = null;
    }

    private IconDescriptor(Geometry geometry)
    {
        MaterialIconKind = null;
        Geometry = geometry;
        PhosphorKind = null;
    }

    private IconDescriptor(PackIconPhosphorIconsKind phosphorKind)
    {
        MaterialIconKind = null;
        Geometry = null;
        PhosphorKind = phosphorKind;
    }

    public MaterialIconKind? MaterialIconKind { get; }
    public Geometry? Geometry { get; }

    // A weight-agnostic Phosphor glyph; AppIcon resolves the concrete weighted variant at render
    // time from its Weight (set by the per-Size styles in Themes/Controls/AppIcon.axaml, or overridden per instance)
    // so the same glyph can be drawn at different weights.
    public PackIconPhosphorIconsKind? PhosphorKind { get; }

    public static implicit operator IconDescriptor(MaterialIconKind kind)
        => new(kind);

    public static implicit operator IconDescriptor(Geometry geometry)
        => new(geometry);

    public static implicit operator IconDescriptor(PackIconPhosphorIconsKind phosphorKind)
        => new(phosphorKind);

    // Resolves a weight-agnostic Phosphor glyph name (as carried across UI-free boundaries, e.g. a
    // GlobalSearchResult's FallbackIcon) to a descriptor. Null/blank/unknown names return null so callers
    // can treat "no icon" and "bad name" the same and fall back to a blank slot.
    public static IconDescriptor? FromPhosphorName(string? name)
        => Enum.TryParse<PackIconPhosphorIconsKind>(name, out var kind) ? kind : null;
}