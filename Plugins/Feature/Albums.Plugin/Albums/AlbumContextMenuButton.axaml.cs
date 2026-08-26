// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.ComponentModel;
using System.Reactive;
using Aurena.UI.Common;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Albums.Plugin.Albums;

internal partial class AlbumContextMenuButton : ReactiveUserControl<AlbumGridItemViewModel>
{
    private readonly List<object> _injectedContextMenuItems = [];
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

        vm.ConfirmDeleteAlbum = () => DeleteCollectionDialog.ShowAsync(this, "Delete Album",
            $"\"{vm.Name}\" will be removed from the library. Optionally delete the files from disk too.",
            "Delete album files from disk");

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
        if (sender is not ContextMenu menu || DataContext is not AlbumGridItemViewModel vm)
        {
            return;
        }

        RefreshContextActions(menu, vm);
    }

    private void RefreshContextActions(ContextMenu menu, AlbumGridItemViewModel vm)
    {
        foreach (var item in _injectedContextMenuItems)
        {
            menu.Items.Remove(item);
        }

        _injectedContextMenuItems.Clear();

        var actions = vm.ContextActions;
        if (actions.Count == 0)
        {
            return;
        }

        var insertAt = menu.Items.Count - 2;

        var sep = new Separator();
        menu.Items.Insert(insertAt++, sep);
        _injectedContextMenuItems.Add(sep);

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
                    Width = 16,
                    Height = 16,
                    Kind = kind
                };
            }

            menu.Items.Insert(insertAt++, item);
            _injectedContextMenuItems.Add(item);
        }
    }

    private void Button_OnClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (AlbumContextMenu is not null && DataContext is AlbumGridItemViewModel vm)
        {
            RefreshContextActions(AlbumContextMenu, vm);
        }

        AlbumContextMenu?.Open(sender as Control);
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