// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.ComponentModel;
using System.Reactive;
using System.Windows.Input;
using Aurena.UI.Common;
using Aurena.UI.Icons;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Albums.Plugin.Albums;

internal partial class AlbumContextMenuButton : ReactiveUserControl<AlbumGridItemViewModel>
{
    private AlbumGridItemViewModel? _currentVm;
    private IDisposable? _interactions;

    public AlbumContextMenuButton()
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

    private void RefreshVmBindings()
    {
        ClearVmBindings();
        _currentVm = DataContext as AlbumGridItemViewModel;
        if (_currentVm is not { } vm)
        {
            return;
        }

        vm.ConfirmReplaceArtwork = () =>
            MessageDialog.ShowConfirmAsync(this, "Replace Artwork",
                "This album already has artwork. Do you want to replace it?");

        vm.ConfirmDeleteAlbum = foreignContent => DeleteCollectionDialog.ShowAsync(this, "Delete Album",
            $"\"{vm.Name}\" will be removed from the library. Optionally delete the files from disk too.",
            "Delete album files from disk",
            ForeignContentWarning.For(foreignContent, "album"));

        _interactions = vm.ImportArtworkInteraction.RegisterHandler(HandleImportArtwork);
    }

    private void ClearVmBindings()
    {
        _interactions?.Dispose();
        _interactions = null;

        if (_currentVm is not { } vm)
        {
            return;
        }

        vm.ConfirmReplaceArtwork = null;
        vm.ConfirmDeleteAlbum = null;
        _currentVm = null;
    }

    private void OnAlbumContextMenuOpening(object? sender, CancelEventArgs e)
    {
        if (sender is ContextMenu menu && DataContext is AlbumGridItemViewModel vm)
        {
            Populate(menu, vm);
        }
    }

    private void Button_OnClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (AlbumContextMenu is not null && DataContext is AlbumGridItemViewModel vm)
        {
            Populate(AlbumContextMenu, vm);
            AlbumContextMenu.Open(sender as Control);
        }
    }

    // Builds the album menu as one ordered list: the album's own items (artwork, rescan, locate) interleaved
    // with whatever is contributed (Export, Merge, Fix durations), sorted by each entry's Order so the menu
    // reads the same regardless of which contributors are present. A separator falls where the Order group
    // (/100) changes, which isolates "Locate" (100) as its own group; the destructive Delete is always last
    // after its own separator. Nothing here names a contributor's feature — Export only appears if contributed.
    private static void Populate(ContextMenu menu, AlbumGridItemViewModel vm)
    {
        menu.Items.Clear();

        var entries = new List<(int Order, string Label, IconDescriptor? Icon, ICommand Command)>
        {
            (AlbumMenuOrder.GetArtwork, "Get album artwork", PackIconPhosphorIconsKind.Palette, vm.GetArtworkCommand),
            (AlbumMenuOrder.ImportArtwork, "Import album artwork", PackIconPhosphorIconsKind.ImageSquare, vm.ImportArtworkCommand),
            (AlbumMenuOrder.Rescan, "Rescan album", PackIconPhosphorIconsKind.Barcode, vm.RescanAlbumCommand),
            (AlbumMenuOrder.AnalyseLoudness, "Analyse loudness", PackIconPhosphorIconsKind.SpeakerHigh, vm.AnalyseLoudnessCommand),
            (AlbumMenuOrder.Locate, "Locate in file system", PackIconPhosphorIconsKind.FolderOpen, vm.RevealLocationCommand)
        };
        entries.AddRange(vm.ContextActions.Select(a => (a.Order, a.Label, a.IconKind, a.Command)));

        int? previousGroup = null;
        foreach (var entry in entries.OrderBy(e => e.Order))
        {
            var group = entry.Order / 100;
            if (previousGroup is { } prior && group != prior)
            {
                menu.Items.Add(new Separator());
            }

            previousGroup = group;
            menu.Items.Add(BuildItem(entry.Label, entry.Icon, entry.Command));
        }

        menu.Items.Add(new Separator());
        var delete = BuildItem("Delete album", PackIconPhosphorIconsKind.Trash, vm.DeleteAlbumCommand);
        delete.Classes.Add("danger"); // themed red — see Themes/Controls/ContextMenu.axaml
        menu.Items.Add(delete);
    }

    private static MenuItem BuildItem(string label, IconDescriptor? icon, ICommand command)
    {
        var item = new MenuItem
        {
            Header = label,
            Command = command
        };
        if (icon is { } kind)
        {
            item.Icon = new AppIcon
            {
                Kind = kind,
                Size = IconSize.Small
            };
        }

        return item;
    }

    private async Task HandleImportArtwork(IInteractionContext<Unit, string?> context)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null || DataContext is not AlbumGridItemViewModel vm)
        {
            context.SetOutput(null);
            return;
        }

        var poolRoot = vm.GetMediaPoolRoot();
        var startFolder = !string.IsNullOrEmpty(poolRoot) && Directory.Exists(poolRoot)
            ? await topLevel.StorageProvider.TryGetFolderFromPathAsync(poolRoot)
            : null;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import Album Artwork",
            AllowMultiple = false,
            SuggestedStartLocation = startFolder,
            FileTypeFilter =
            [
                new FilePickerFileType("Image Files")
                {
                    Patterns = ["*.jpg", "*.jpeg", "*.png", "*.webp", "*.bmp", "*.gif", "*.tiff"],
                    MimeTypes = ["image/*"]
                }
            ]
        });

        context.SetOutput(files.Count > 0 ? files[0].Path.LocalPath : null);
    }
}