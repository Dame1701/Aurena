// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.ComponentModel;
using Aurena.UI.Common;
using Avalonia.Controls;
using Avalonia.Interactivity;
using IconPacks.Avalonia.PhosphorIcons;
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

    private void Populate(ContextMenu menu, PlaylistViewModel vm)
    {
        menu.Items.Clear();

        // An imported playlist gets its own "Locate in file system" entry at the top, opening the folder that
        // holds its linked .m3u8 — the same action albums and retro collections offer.
        if (vm.IsImported)
        {
            menu.Items.Add(new MenuItem
            {
                Header = "Locate in file system",
                Command = vm.RevealLocationCommand,
                Icon = new AppIcon
                {
                    Width = 16,
                    Height = 16,
                    Kind = PackIconPhosphorIconsKind.FolderOpen
                }
            });
            if (vm.ContextActions.Count > 0)
            {
                menu.Items.Add(new Separator());
            }
        }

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

        // Every user-created playlist (manual, smart, imported) gets a Delete entry — the system built-ins
        // (Recently Added, …) don't, matching the editor's delete gate. For an imported one the label makes
        // clear the linked files survive; for the rest it deletes just the playlist.
        if (vm.CanDelete)
        {
            if (menu.Items.Count > 0)
            {
                menu.Items.Add(new Separator());
            }

            var delete = new MenuItem
            {
                Header = vm.IsImported ? "Delete (keeps linked files)" : "Delete playlist",
                Icon = new AppIcon
                {
                    Width = 16,
                    Height = 16,
                    Kind = PackIconPhosphorIconsKind.Trash
                }
            };
            delete.Classes.Add("danger"); // themed red — see Themes/Controls/ContextMenu.axaml
            delete.Click += (_, _) => ConfirmDeleteAsync(vm);
            menu.Items.Add(delete);
        }
    }

    private async void ConfirmDeleteAsync(PlaylistViewModel vm)
    {
        var (title, message) = vm.IsImported
            ? ("Delete imported playlist",
                $"Remove '{vm.Name}' from your library? The linked audio files will be left where they are.")
            : ("Delete Playlist", $"Are you sure you want to delete '{vm.Name}'?");

        if (await MessageDialog.ShowConfirmAsync(this, title, message) && vm.DeleteCommand.CanExecute(null))
        {
            vm.DeleteCommand.Execute(null);
        }
    }
}