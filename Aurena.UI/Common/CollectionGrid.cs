// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections;
using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;

namespace Aurena.UI.Common;

/// <summary>
///     The shared scrolling, uniform-width media grid used by every collection tab
///     (albums, retro modules, podcast subscriptions).  Wraps a <c>ScrollViewer</c> +
///     <c>ItemsRepeater</c> + <c>UniformGridLayout</c> so the column width, stretch and
///     scroll behaviour are defined once and can never drift between tabs.
/// </summary>
/// <remarks>
///     Each tab supplies its own <see cref="ItemsSource" /> and an <see cref="ItemTemplate" />
///     (typically a <see cref="CollectionTile" />).  The tile sizes itself square from the
///     repeater's layout, so the only knob here is the fixed <c>MinItemWidth</c> in the
///     template — kept uniform on purpose.
/// </remarks>
public class CollectionGrid : TemplatedControl
{
    public static readonly StyledProperty<IEnumerable?> ItemsSourceProperty =
        AvaloniaProperty.Register<CollectionGrid, IEnumerable?>(nameof(ItemsSource));

    public static readonly StyledProperty<IDataTemplate?> ItemTemplateProperty =
        AvaloniaProperty.Register<CollectionGrid, IDataTemplate?>(nameof(ItemTemplate));

    public IEnumerable? ItemsSource
    {
        get => GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public IDataTemplate? ItemTemplate
    {
        get => GetValue(ItemTemplateProperty);
        set => SetValue(ItemTemplateProperty, value);
    }
}