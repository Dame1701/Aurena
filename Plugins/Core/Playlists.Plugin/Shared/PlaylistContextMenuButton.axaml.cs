// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.ComponentModel;
using Aurena.UI.Common;
using Avalonia;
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
    private PlaylistViewModel? _currentVm;

    public PlaylistContextMenuButton()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => RefreshVmBindings();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        RefreshVmBindings();
        base.OnAttachedToVisualTree(e);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ClearVmBindings();
        base.OnDetachedFromVisualTree(e);
    }

    // Supplies this row's playlist VM with the confirm dialog its Delete command needs: the VM owns the
    // command, the view owns the dialog, the parent window, and the imported-vs-library copy. Mirrors
    // AlbumContextMenuButton — re-bound whenever the row is recycled onto a different playlist.
    private void RefreshVmBindings()
    {
        ClearVmBindings();
        _currentVm = DataContext as PlaylistViewModel;
        if (_currentVm is not { } vm)
        {
            return;
        }

        vm.ConfirmDelete = () =>
        {
            var (title, message) = vm.IsImported
                ? ("Delete imported playlist",
                    $"Remove '{vm.Name}' from your library? The linked audio files will be left where they are.")
                : ("Delete Playlist", $"Are you sure you want to delete '{vm.Name}'?");
            return MessageDialog.ShowConfirmAsync(this, title, message);
        };
    }

    private void ClearVmBindings()
    {
        if (_currentVm is { } vm)
        {
            vm.ConfirmDelete = null;
        }

        _currentVm = null;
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

        // Contributed actions first (e.g. "Export…").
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

        // An imported playlist's "Locate in file system" (opening the folder that holds its linked .m3u8) is
        // isolated in its own group, the last utility before the delete separator — the same slot the reveal
        // takes in every menu. A leading separator sets it apart from the contributed tools above (if any).
        if (vm.IsImported)
        {
            if (menu.Items.Count > 0)
            {
                menu.Items.Add(new Separator());
            }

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
                Command = vm.DeleteCommand, // confirms via the view-supplied ConfirmDelete, then removes
                Icon = new AppIcon
                {
                    Width = 16,
                    Height = 16,
                    Kind = PackIconPhosphorIconsKind.Trash
                }
            };
            delete.Classes.Add("danger"); // themed red — see Themes/Controls/ContextMenu.axaml
            menu.Items.Add(delete);
        }
    }
}