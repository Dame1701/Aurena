// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.UI.Common;
using Aurena.UI.Icons;
using Avalonia.Controls;

namespace Aurena.UI.TrackList;

// Populates a track row's context menu from its contributed actions, each with the same small icon the
// collection context menus use. Shared by every details track list (album, retro, …) so the row menu is
// rendered identically — the actions are data-driven, so the icons ride on the action metadata rather than
// being hard-coded per menu the way the static collection menus (Podcast, Album header) are.
public static class TrackContextMenu
{
    // Rebuilds the menu's items and returns whether any were added, so the caller can cancel opening an empty
    // menu. Icons follow the label so an action without one still aligns under the icon'd entries.
    public static bool Populate(ContextMenu menu, IReadOnlyList<TrackContextActionViewModel> actions)
    {
        menu.Items.Clear();
        foreach (var action in actions)
        {
            var item = new MenuItem
            {
                Header = action.Label,
                Command = action.Command
            };
            if (action.IconKind is { } kind)
            {
                item.Icon = new AppIcon
                {
                    Kind = kind,
                    Size = IconSize.Small
                };
            }

            menu.Items.Add(item);
        }

        return actions.Count > 0;
    }
}
