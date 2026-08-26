// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel;
using Aurena.UI.Common;
using Aurena.UI.Icons;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI.Avalonia;

namespace RetroFormats.Plugin.Library;

/// <summary>
///     The retro grid tile's context-menu button (docs/workflow-engine-plan.md §12.7, R4). Retro has no menu
///     entries of its own — the menu is purely whatever other plugins contribute via
///     <c>ICollectionContextAction</c> ("Export…"), so it is built entirely from the view-model's
///     <see cref="RetroCollectionViewModel.ContextActions" />. Mirrors <c>AlbumContextMenuButton</c>: the items
///     are constructed in code rather than data-templated, which avoids the nested-<c>MenuItem</c> pitfall.
/// </summary>
internal partial class RetroContextMenuButton : ReactiveUserControl<RetroCollectionViewModel>
{
    public RetroContextMenuButton()
    {
        InitializeComponent();
    }

    private void OnContextMenuOpening(object? sender, CancelEventArgs e)
    {
        if (sender is ContextMenu menu && DataContext is RetroCollectionViewModel vm)
        {
            Populate(menu, vm);
        }
    }

    private void Button_OnClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (RetroContextMenu is not null && DataContext is RetroCollectionViewModel vm)
        {
            Populate(RetroContextMenu, vm);
            RetroContextMenu.Open(sender as Control);
        }
    }

    private void Populate(ContextMenu menu, RetroCollectionViewModel vm)
    {
        menu.Items.Clear();

        // The delete confirmation is owned by a control (a dialog needs a window owner), so wire it onto the
        // view-model each time the menu opens — mirroring AlbumContextMenuButton.
        vm.ConfirmDelete = () => DeleteCollectionDialog.ShowAsync(this, "Delete Collection",
            $"\"{vm.Name}\" will be removed from the library. Optionally delete the files from disk too.",
            "Delete collection files from disk");

        // A retro-owned entry, always present: it opens this collection's own folder. Contributed actions
        // (e.g. "Export…") follow, after a separator when there are any.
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

        // A retro-owned destructive entry, always last after a separator — the same shape and error-red
        // styling as the album delete.
        menu.Items.Add(new Separator());
        menu.Items.Add(BuildDeleteItem(vm));
    }

    private MenuItem BuildDeleteItem(RetroCollectionViewModel vm)
    {
        var errorBrush = this.TryFindResource("AurenaErrorForegroundBrush", ActualThemeVariant, out var brush)
            ? brush as IBrush
            : null;

        var item = new MenuItem
        {
            Header = "Delete collection",
            Command = vm.DeleteCommand,
            Icon = new AppIcon
            {
                Width = 16,
                Height = 16,
                Kind = PackIconPhosphorIconsKind.Trash,
                Foreground = errorBrush
            }
        };
        if (errorBrush is not null)
        {
            item.Foreground = errorBrush;
        }

        return item;
    }
}
