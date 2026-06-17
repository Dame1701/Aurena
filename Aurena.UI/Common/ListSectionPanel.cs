// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;

namespace Aurena.UI.Common;

/// <summary>
///     A <see cref="SectionPanel" /> variant tuned for a list (or single control) over an
///     optional toolbar.  The content card uses a tight inset instead of the roomy settings
///     padding, and when <see cref="Footer" /> is set a full-width divider separates the
///     content from a padded toolbar — matching the Album/Podcast/Retro grid footer look.
/// </summary>
/// <remarks>
///     Always expanded (no collapse chevron): list panels are permanent, so
///     <see cref="SectionPanel.IsExpandable" /> defaults to <c>false</c> here.  Leave
///     <see cref="Footer" /> unset for a list-only panel (tight inset, no divider).
/// </remarks>
public class ListSectionPanel : SectionPanel
{
    /// <summary>
    ///     Optional toolbar shown beneath the content, separated by a divider line.
    ///     When <c>null</c> the panel is list-only and no divider is drawn.
    /// </summary>
    public static readonly StyledProperty<object?> FooterProperty =
        AvaloniaProperty.Register<ListSectionPanel, object?>(nameof(Footer));

    static ListSectionPanel()
    {
        IsExpandableProperty.OverrideDefaultValue<ListSectionPanel>(false);
    }

    public object? Footer
    {
        get => GetValue(FooterProperty);
        set => SetValue(FooterProperty, value);
    }
}
