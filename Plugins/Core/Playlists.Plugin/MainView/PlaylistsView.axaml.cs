// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using Aurena.UI.Common;
using Aurena.UI.Reactive;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Playlists.Plugin.Shared;
using ReactiveUI.Avalonia;

namespace Playlists.Plugin.MainView;

public partial class PlaylistsView : ReactiveUserControl<PlaylistsViewModel>
{
    // The playlist file kinds a drop or the picker accepts.
    private static readonly string[] PlaylistExtensions = [".m3u8", ".m3u"];

    public PlaylistsView()
    {
        InitializeComponent();

        // A playlist file dropped anywhere on the tab auto-imports; the button routes through the same VM.
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);

        this.WhenActivated(disposables =>
        {
            if (ViewModel is null)
            {
                return;
            }

            // The file picker and the outcome dialog need a TopLevel, which only the view has.
            ViewModel.PickPlaylistFile = PickPlaylistFileAsync;
            ViewModel.ShowImportMessage = message => MessageDialog.ShowAsync(this, "Import playlist", message);

            Disposable.Create(() =>
            {
                ViewModel.PickPlaylistFile = null;
                ViewModel.ShowImportMessage = null;
            }).DisposeWith(disposables);
        });
    }

    private static string? PlaylistPathFrom(DragEventArgs e)
        => e.DataTransfer?.TryGetFiles()?
            .Select(f => f.TryGetLocalPath())
            .FirstOrDefault(p => p is not null && PlaylistExtensions.Contains(
                Path.GetExtension(p), StringComparer.OrdinalIgnoreCase));

    // Only offer the copy cursor when the drag actually carries a playlist file, so dragging anything else
    // over the tab reads as "not a drop target".
    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = PlaylistPathFrom(e) is not null ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        e.Handled = true;
        if (ViewModel is { } vm && PlaylistPathFrom(e) is { } path)
        {
            _ = vm.ImportFromFileAsync(path);
        }
    }

    private async Task<string?> PickPlaylistFileAsync()
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel)
        {
            return null;
        }

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import a playlist",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Playlists")
                {
                    Patterns = ["*.m3u8", "*.m3u"]
                }
            ]
        });

        return files.Count >= 1 ? files[0].Path.LocalPath : null;
    }

    // Commit on Enter, cancel on Escape — handlers live here now that the inline rename field is hosted
    // in the shared CollectionTile's caption slot rather than a per-item view. They act on the row's own
    // PlaylistViewModel (the TextBox DataContext), not this view's VM.
    // ReSharper disable once UnusedMember.Local
    private void PlaylistRenameTextBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox { DataContext: PlaylistViewModel vm })
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Return or Key.Enter:
                vm.CommitRenameCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Escape:
                vm.CancelRenameCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }

    // ReSharper disable once UnusedMember.Local
    private void PlaylistRenameTextBox_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: PlaylistViewModel vm } && vm.IsRenaming)
        {
            vm.CommitRenameCommand.Execute(null);
        }
    }
}