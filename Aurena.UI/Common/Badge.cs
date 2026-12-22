// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace Aurena.UI.Common;

/// <summary>
///     A small outlined pill for a short, capitalised label — a scan "New" / "Updated" marker, a
///     retro track's target machine, and so on.  The single source of the pill visual (border,
///     padding, micro font); callers set <see cref="Text" /> and either pick a <see cref="Variant" />
///     for a themed colour or supply an explicit <see cref="Tint" /> to colour the pill per-item (a
///     file-type / platform badge, where each type keeps its own colour everywhere).  Reads the same in
///     light and dark because the pill is outlined, not filled.
/// </summary>
public class Badge : TemplatedControl
{
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<Badge, string?>(nameof(Text));

    public static readonly StyledProperty<BadgeVariant> VariantProperty =
        AvaloniaProperty.Register<Badge, BadgeVariant>(nameof(Variant));

    public static readonly StyledProperty<IBrush?> TintProperty =
        AvaloniaProperty.Register<Badge, IBrush?>(nameof(Tint));

    // Mirrors "Tint is set", so the template can select the per-item colour over the Variant styles — Avalonia
    // style selectors can't match "property not null", so the tinted styles key off this instead.
    public static readonly StyledProperty<bool> HasTintProperty =
        AvaloniaProperty.Register<Badge, bool>(nameof(HasTint));

    public static readonly StyledProperty<bool> FilledProperty =
        AvaloniaProperty.Register<Badge, bool>(nameof(Filled));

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

    /// <summary>
    ///     A per-item colour for the pill's border and text. When set it overrides <see cref="Variant" />, so
    ///     a given badge (e.g. FLAC) reads in its own colour everywhere. Null falls back to the Variant style.
    /// </summary>
    public IBrush? Tint
    {
        get => GetValue(TintProperty);
        set => SetValue(TintProperty, value);
    }

    public bool HasTint
    {
        get => GetValue(HasTintProperty);
        private set => SetValue(HasTintProperty, value);
    }

    /// <summary>
    ///     Inverts the pill: the <see cref="Tint" /> fills the background and the label reads in the surface
    ///     colour (a knockout), instead of the default outlined look. Used to show a selected filter chip.
    /// </summary>
    public bool Filled
    {
        get => GetValue(FilledProperty);
        set => SetValue(FilledProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TintProperty)
        {
            HasTint = Tint is not null;
        }
    }
}