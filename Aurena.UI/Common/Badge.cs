// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls.Primitives;

namespace Aurena.UI.Common;

/// <summary>
///     A small outlined pill for a short, capitalised label — a scan "New" / "Updated" marker, a
///     retro track's target machine, and so on.  The single source of the pill visual (border,
///     padding, micro font); callers set <see cref="Text" /> and pick a <see cref="Variant" /> for
///     colour.  Reads the same in light and dark because both variants are outlined, not filled.
/// </summary>
public class Badge : TemplatedControl
{
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<Badge, string?>(nameof(Text));

    public static readonly StyledProperty<BadgeVariant> VariantProperty =
        AvaloniaProperty.Register<Badge, BadgeVariant>(nameof(Variant));

    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public BadgeVariant Variant
    {
        get => GetValue(VariantProperty);
        set => SetValue(VariantProperty, value);
    }
}
