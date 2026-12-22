// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls.Primitives;

namespace Aurena.UI.Common;

/// <summary>
///     The two-group badge filter bar shared by the global search and the retro grid: a strip of format chips
///     pinned to the left and a strip of machine chips pinned to the right, on one row. Bind
///     <see cref="FormatItemsSource" /> and <see cref="MachineItemsSource" /> to the two chip collections
///     (typically a <see cref="BadgeFacetGroups" />' <c>Formats</c> / <c>Machines</c>). The left/right split and
///     the chip visual live in the control's theme, so every filter bar reads the same; the consumer only
///     supplies the facets and controls the bar's own visibility (collapse it when there is nothing to filter).
///     An optional <see cref="ClearCommand" /> shows a trailing "clear filters" button; leave it unset to omit
///     the button entirely.
/// </summary>
public sealed class BadgeFilterBar : TemplatedControl
{
    public static readonly StyledProperty<IEnumerable?> FormatItemsSourceProperty =
        AvaloniaProperty.Register<BadgeFilterBar, IEnumerable?>(nameof(FormatItemsSource));

    public static readonly StyledProperty<IEnumerable?> MachineItemsSourceProperty =
        AvaloniaProperty.Register<BadgeFilterBar, IEnumerable?>(nameof(MachineItemsSource));

    // Clears the current facet selection. When bound, a trailing icon button appears; the command's own
    // can-execute (each consumer gates it on "a filter is active") greys the button when there is nothing to
    // clear. Unset ⇒ no button, so the bar stays usable without a clear affordance.
    public static readonly StyledProperty<ICommand?> ClearCommandProperty =
        AvaloniaProperty.Register<BadgeFilterBar, ICommand?>(nameof(ClearCommand));

    public IEnumerable? FormatItemsSource
    {
        get => GetValue(FormatItemsSourceProperty);
        set => SetValue(FormatItemsSourceProperty, value);
    }

    public IEnumerable? MachineItemsSource
    {
        get => GetValue(MachineItemsSourceProperty);
        set => SetValue(MachineItemsSourceProperty, value);
    }

    public ICommand? ClearCommand
    {
        get => GetValue(ClearCommandProperty);
        set => SetValue(ClearCommandProperty, value);
    }
}