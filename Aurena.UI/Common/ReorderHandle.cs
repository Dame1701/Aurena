// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Icons;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using IconPacks.Avalonia.PhosphorIcons;

namespace Aurena.UI.Common;

/// <summary>
///     The grip a row is picked up by to reorder it. One control rather than markup repeated per list, so
///     the affordance is identical everywhere a list can be reordered — album tracks, playlist entries, the
///     play queue. Public because the rows live in the feature plugins.
///     <para>
///         Where a row is a form (the album editor, whose cells claim the pointer on press) the handle is
///         the only surface that starts a drag; where the whole row is draggable it is the visible hint that
///         the row can be moved. Either way it is the same grip in the same place.
///     </para>
/// </summary>
public sealed class ReorderHandle : ContentControl
{
    public ReorderHandle()
    {
        Background = Brushes.Transparent;
        Cursor = new Cursor(StandardCursorType.Hand);
        Width = 28;
        VerticalAlignment = VerticalAlignment.Stretch;
        HorizontalContentAlignment = HorizontalAlignment.Center;
        VerticalContentAlignment = VerticalAlignment.Center;
        Content = new AppIcon
        {
            Kind = PackIconPhosphorIconsKind.DotsSixVertical,
            Size = IconSize.Medium,
            Opacity = 0.5
        };

        ToolTip.SetTip(this, "Drag to reorder");
    }
}