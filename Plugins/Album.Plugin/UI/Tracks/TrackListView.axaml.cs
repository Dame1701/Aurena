// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel;
using System.Reactive.Disposables.Fluent;
using Album.Plugin.UI.Albums;
using Audora.UI.Common;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Album.Plugin.UI.Tracks;

public partial class TrackListView : ReactiveUserControl<TrackListViewModel>
{
    private readonly List<object> _injectedContextMenuItems = [];

    public TrackListView()
    {
        InitializeComponent();

        this.WhenActivated(d =>
        {
            if (ViewModel is null)
            {
                return;
            }

            ViewModel.WhenAnyValue(x => x.SelectedItemIndex)
                .Subscribe(index =>
                {
                    if (index >= 0)
                    {
                        Dispatcher.UIThread.Post(
                            () => TrackListBox.ScrollIntoView(index),
                            DispatcherPriority.Background);
                    }
                })
                .DisposeWith(d);

            ViewModel.WhenAnyValue(x => x.CurrentAlbumViewModel)
                .Subscribe(albumVm =>
                {
                    if (albumVm is null)
                    {
                        return;
                    }

                    albumVm.ConfirmReplaceArtwork = () =>
                        MessageDialog.ShowConfirmAsync(this, "Replace Artwork",
                            "This album already has artwork. Do you want to replace it?");

                    albumVm.ConfirmDeleteAlbum = () =>
                        MessageDialog.ShowConfirmAsync(this, "Delete Album",
                            $"Are you sure you want to delete \"{albumVm.Name}\"? This will permanently remove the album and its files from disk.");
                })
                .DisposeWith(d);
        });
    }

    private void OnAlbumContextMenuOpening(object? sender, CancelEventArgs e)
    {
        if (sender is not ContextMenu menu || ViewModel?.CurrentAlbumViewModel is not { } vm)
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
            var item = new MenuItem { Header = action.Label, Command = action.Command };
            if (action.IconKind is { } kind)
            {
                item.Icon = new AppIcon { Width = 16, Height = 16, Kind = kind };
            }

            menu.Items.Insert(insertAt++, item);
            _injectedContextMenuItems.Add(item);
        }
    }

    private void AlbumContextMenuButton_OnClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (AlbumContextMenu is not null && ViewModel?.CurrentAlbumViewModel is { } vm)
        {
            RefreshContextActions(AlbumContextMenu, vm);
        }

        AlbumContextMenu?.Open(sender as Control);
    }

    private async void ImportArtworkMenuItem_OnClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel?.CurrentAlbumViewModel is not { } vm)
        {
            return;
        }

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            return;
        }

        var poolRoot = await vm.GetMediaPoolRootAsync();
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

        if (files.Count == 0)
        {
            return;
        }

        await vm.ApplyImportedArtworkAsync(files[0].Path.LocalPath);
    }
}