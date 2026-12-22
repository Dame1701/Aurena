// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.ComponentModel;
using Aurena.UI.Common;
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

    private void Populate(ContextMenu menu, RetroCollectionViewModel vm)
    {
        menu.Items.Clear();

        // The delete confirmation is owned by a control (a dialog needs a window owner), so wire it onto the
        // view-model each time the menu opens — mirroring AlbumContextMenuButton.
        vm.ConfirmDelete = foreignContent => DeleteCollectionDialog.ShowAsync(this, "Delete Collection",
            $"\"{vm.Name}\" will be removed from the library. Optionally delete the files from disk too.",
            "Delete collection files from disk",
            ForeignContentWarning.For(foreignContent, "collection"));

        // Contributed actions first (e.g. "Export…" when AudioTransformation is present).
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

        // The retro-owned "Locate in file system" (opens the collection's folder) is isolated in its own group,
        // the last utility before the delete separator — the same slot the reveal takes in every menu. A leading
        // separator sets it apart from the contributed tools above (only when there are any).
        if (vm.ContextActions.Count > 0)
        {
            menu.Items.Add(new Separator());
        }

        menu.Items.Add(new MenuItem
        {
            Header = "Analyse loudness",
            Command = vm.AnalyseLoudnessCommand,
            Icon = new AppIcon
            {
                Width = 16,
                Height = 16,
                Kind = PackIconPhosphorIconsKind.SpeakerHigh
            }
        });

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

        // A retro-owned destructive entry, always last after a separator — the "danger" class gives it the same
        // error-red label + icon as the album delete, from the central MenuItem.danger style.
        menu.Items.Add(new Separator());
        menu.Items.Add(BuildDeleteItem(vm));
    }

    private static MenuItem BuildDeleteItem(RetroCollectionViewModel vm)
    {
        var item = new MenuItem
        {
            Classes =
            {
                "danger"
            },
            Header = "Delete collection",
            Command = vm.DeleteCommand,
            Icon = new AppIcon
            {
                Width = 16,
                Height = 16,
                Kind = PackIconPhosphorIconsKind.Trash
            }
        };

        return item;
    }
}