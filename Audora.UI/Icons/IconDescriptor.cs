// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel;
using Avalonia.Media;
using Material.Icons;

namespace Audora.UI.Icons;

[TypeConverter(typeof(IconDescriptorTypeConverter))]
public readonly struct IconDescriptor
{
    private IconDescriptor(MaterialIconKind kind)
    {
        MaterialIconKind = kind;
        Geometry = null;
    }

    private IconDescriptor(Geometry geometry)
    {
        MaterialIconKind = null;
        Geometry = geometry;
    }

    public MaterialIconKind? MaterialIconKind { get; }
    public Geometry? Geometry { get; }

    public static implicit operator IconDescriptor(MaterialIconKind kind)
    {
        return new IconDescriptor(kind);
    }

    public static implicit operator IconDescriptor(Geometry geometry)
    {
        return new IconDescriptor(geometry);
    }
}