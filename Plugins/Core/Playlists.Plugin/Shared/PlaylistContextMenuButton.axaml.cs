// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel;
using Aurena.UI.Common;
using Avalonia.Controls;
using Avalonia.Interactivity;
using ReactiveUI.Avalonia;

namespace Playlists.Plugin.Shared;

/// <summary>
///     A playlist's context-menu button. Playlists have no menu entries of their own — the menu is purely
///     whatever other plugins contribute via <c>ICollectionContextAction</c> ("Export…"), so it is built
///     entirely from the view-model's <see cref="PlaylistViewModel.ContextActions" />. Mirrors
///     <c>RetroContextMenuButton</c> / <c>AlbumContextMenuButton</c>: the items are constructed in code rather
///     than data-templated, which avoids the nested-<c>MenuItem</c> pitfall.
/// </summary>
internal partial class PlaylistContextMenuButton : ReactiveUserControl<PlaylistViewModel>
{
    public PlaylistContextMenuButton()
    {
        InitializeComponent();
    }

    private void OnContextMenuOpening(object? sender, CancelEventArgs e)
    {
        if (sender is ContextMenu menu && DataContext is PlaylistViewModel vm)
        {
            Populate(menu, vm);
        }
    }

    private void Button_OnClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (PlaylistContextMenu is not null && DataContext is PlaylistViewModel vm)
        {
            Populate(PlaylistContextMenu, vm);
            PlaylistContextMenu.Open(sender as Control);
        }
    }

    private static void Populate(ContextMenu menu, PlaylistViewModel vm)
    {
        menu.Items.Clear();
        foreach (var action in vm.ContextActions)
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
                    Width = 16,
                    Height = 16,
                    Kind = kind
                };
            }

            menu.Items.Add(item);
        }
    }
}
