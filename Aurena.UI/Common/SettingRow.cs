// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls;

namespace Aurena.UI.Common;

/// <summary>
///     A single settings row: a title with an optional grey description on the left and an
///     optional control (the <see cref="ContentControl.Content" />) on the right.  Centralises
///     the editor row typography, spacing and description colour so it's tweaked in one place.
/// </summary>
/// <remarks>
///     <see cref="Description" /> empty collapses the description line; a null
///     <see cref="ContentControl.Content" /> collapses the right-hand control column (for
///     title/description-only rows). <see cref="DescriptionContent" /> replaces the plain description
///     where part of it needs its own formatting — a term picked out in the accent colour, say — which a
///     string property cannot express.
/// </remarks>
public class SettingRow : ContentControl
{
    public static readonly StyledProperty<string> TitleProperty =
        AvaloniaProperty.Register<SettingRow, string>(nameof(Title), string.Empty);

    public static readonly StyledProperty<string> DescriptionProperty =
        AvaloniaProperty.Register<SettingRow, string>(nameof(Description), string.Empty);

    public static readonly StyledProperty<object?> DescriptionContentProperty =
        AvaloniaProperty.Register<SettingRow, object?>(nameof(DescriptionContent));

    public string Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Description
    {
        get => GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    /// <summary>
    ///     A description built from elements rather than a string, for a row whose explanation needs
    ///     formatting the plain <see cref="Description" /> cannot carry. Takes the place of that line when
    ///     set; give its text blocks the <c>description-line</c> class to inherit the row's own typography
    ///     rather than restating it.
    /// </summary>
    public object? DescriptionContent
    {
        get => GetValue(DescriptionContentProperty);
        set => SetValue(DescriptionContentProperty, value);
    }
}