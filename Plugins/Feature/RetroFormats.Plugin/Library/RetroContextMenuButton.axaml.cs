// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel;
using Aurena.UI.Common;
using Aurena.UI.Icons;
using Avalonia.Controls;
using Avalonia.Interactivity;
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

    private static void Populate(ContextMenu menu, RetroCollectionViewModel vm)
    {
        menu.Items.Clear();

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
    }
}
