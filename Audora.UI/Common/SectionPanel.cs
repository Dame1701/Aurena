// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;

namespace Audora.UI.Common;

/// <summary>
///     A titled card used throughout editor views to group related settings.
///     Renders a small section label above a rounded, background-filled border
///     that contains arbitrary <see cref="ContentControl.Content" />.
/// </summary>
/// <remarks>
///     The internal layout uses <c>Grid RowDefinitions="Auto,*"</c> so the content
///     border stretches to fill available height when placed in a <c>*</c> Grid row,
///     and auto-sizes when placed in a <c>StackPanel</c> or <c>Auto</c> row.
///     <para>
///         Set <see cref="ContentHeight" /> to a fixed pixel value only when the
///         content area needs a specific height (e.g. the Spectrum VU meter).
///         Leave it as <see cref="double.NaN" /> (the default) for auto-sizing.
///     </para>
/// </remarks>
public class SectionPanel : ContentControl
{
    public static readonly StyledProperty<string> TitleProperty =
        AvaloniaProperty.Register<SectionPanel, string>(nameof(Title), defaultValue: string.Empty);

    /// <summary>
    ///     Optional fixed height for the content border.  Defaults to
    ///     <see cref="double.NaN" /> which lets the border auto-size to its content.
    /// </summary>
    public static readonly StyledProperty<double> ContentHeightProperty =
        AvaloniaProperty.Register<SectionPanel, double>(nameof(ContentHeight), defaultValue: double.NaN);

    public string Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public double ContentHeight
    {
        get => GetValue(ContentHeightProperty);
        set => SetValue(ContentHeightProperty, value);
    }
}
