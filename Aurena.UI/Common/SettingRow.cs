// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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
///     title/description-only rows).
/// </remarks>
public class SettingRow : ContentControl
{
    public static readonly StyledProperty<string> TitleProperty =
        AvaloniaProperty.Register<SettingRow, string>(nameof(Title), string.Empty);

    public static readonly StyledProperty<string> DescriptionProperty =
        AvaloniaProperty.Register<SettingRow, string>(nameof(Description), string.Empty);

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
}
