// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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
    {
        return new IconDescriptor(kind);
    }

    public static implicit operator IconDescriptor(Geometry geometry)
    {
        return new IconDescriptor(geometry);
    }

    public static implicit operator IconDescriptor(PackIconPhosphorIconsKind phosphorKind)
    {
        return new IconDescriptor(phosphorKind);
    }
}
