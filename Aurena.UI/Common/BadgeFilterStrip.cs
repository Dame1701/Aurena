// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections;
using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;

namespace Aurena.UI.Common;

/// <summary>
///     A wrapping strip of toggleable badge-filter chips — the single filter-strip visual shared by the
///     global search and the retro grid. Bind <see cref="ItemsSource" /> to a collection of
///     <see cref="BadgeFacetViewModel" />; each renders as an outlined pill that fills solid when selected.
///     The chip template, the accent colouring and the bare-button hover behaviour all live in the control's
///     theme, so a filter strip reads and behaves identically wherever it appears — a consumer just supplies
///     the facets and lays the strips out (a plugin can place two side by side, one per facet group).
/// </summary>
/// <remarks>
///     <see cref="WrapAlignment" /> pushes the chips to the left (default) or right within the strip, so a
///     split layout can pin one group to each end.
/// </remarks>
public sealed class BadgeFilterStrip : TemplatedControl
{
    public static readonly StyledProperty<IEnumerable?> ItemsSourceProperty =
        AvaloniaProperty.Register<BadgeFilterStrip, IEnumerable?>(nameof(ItemsSource));

    public static readonly StyledProperty<HorizontalAlignment> WrapAlignmentProperty =
        AvaloniaProperty.Register<BadgeFilterStrip, HorizontalAlignment>(
            nameof(WrapAlignment), HorizontalAlignment.Left);

    public IEnumerable? ItemsSource
    {
        get => GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public HorizontalAlignment WrapAlignment
    {
        get => GetValue(WrapAlignmentProperty);
        set => SetValue(WrapAlignmentProperty, value);
    }
}