// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using Avalonia.Markup.Xaml;
using IconPacks.Avalonia.PhosphorIcons;

namespace Aurena.UI.Icons;

// XAML markup extension for Phosphor icons: Kind="{icons:Phosphor FloppyDisk}". Pass a weight-
// agnostic base glyph (the un-suffixed enum value); AppIcon picks the actual weight from its Size
// via the per-Size styles in Themes/Controls/AppIcon.axaml, with AppIcon.Weight as a per-instance override. Returns an IconDescriptor
// (carrying the base kind for deferred resolution) so the XAML IL compiler gets the exact type
// AppIcon.Kind expects. Writing a weighted value (e.g. FloppyDiskThin) still works — AppIcon
// normalises it back to the base before applying the resolved weight.
public sealed class PhosphorExtension : MarkupExtension
{
    public PhosphorExtension()
    {
    }

    public PhosphorExtension(PackIconPhosphorIconsKind kind)
    {
        Kind = kind;
    }

    public PackIconPhosphorIconsKind Kind { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        return (IconDescriptor)Kind;
    }
}
