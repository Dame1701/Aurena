// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Icons;
using Avalonia;
using Avalonia.Controls;

namespace Aurena.UI.Common;

/// <summary>
///     A centred "nothing here" placeholder: a dimmed <see cref="Icon" />, a <see cref="Heading" />,
///     an optional <see cref="Description" /> and an optional action (the
///     <see cref="ContentControl.Content" />, usually a button).  Standardises the icon size and
///     dimming, the heading size and the description colour so every empty state across the app
///     reads the same — tweak the look in the template (Themes/Controls/EmptyState.axaml) once.
/// </summary>
/// <remarks>
///     <see cref="Description" /> empty collapses the description line; a null
///     <see cref="ContentControl.Content" /> collapses the action area.  This is for genuine
///     empty states only — transient loading states (progress bar / spinner) keep their own layout.
/// </remarks>
public class EmptyState : ContentControl
{
    public static readonly StyledProperty<IconDescriptor> IconProperty =
        AvaloniaProperty.Register<EmptyState, IconDescriptor>(nameof(Icon));

    public static readonly StyledProperty<string> HeadingProperty =
        AvaloniaProperty.Register<EmptyState, string>(nameof(Heading), string.Empty);

    public static readonly StyledProperty<string> DescriptionProperty =
        AvaloniaProperty.Register<EmptyState, string>(nameof(Description), string.Empty);

    public IconDescriptor Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public string Heading
    {
        get => GetValue(HeadingProperty);
        set => SetValue(HeadingProperty, value);
    }

    public string Description
    {
        get => GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }
}