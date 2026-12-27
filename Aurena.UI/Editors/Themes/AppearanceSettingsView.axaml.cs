// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using Aurena.UI.Common;
using Aurena.UI.Reactive;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using ReactiveUI.Avalonia;
using Serilog;

namespace Aurena.UI.Editors;

internal partial class AppearanceSettingsView : ReactiveUserControl<ThemesEditorViewModel>
{
    // The extension of a downloadable skin pack (a ZIP under another name), matched case-insensitively.
    private const string SkinExtension = ".skin";

    public AppearanceSettingsView()
    {
        InitializeComponent();

        this.WhenActivated(disposables =>
        {
            Observable
                .FromEventPattern<RoutedEventArgs>(
                    h => ResetSkinsButton.Click += h,
                    h => ResetSkinsButton.Click -= h)
                .SelectMany(_ => Observable.FromAsync(HandleResetSkinsClickAsync))
                .Subscribe(_ => { }, ex => Log.Logger.Error(ex, "Reset built-in skins failed"))
                .DisposeWith(disposables);

            Observable
                .FromEventPattern<RoutedEventArgs>(
                    h => RefreshSkinsButton.Click += h,
                    h => RefreshSkinsButton.Click -= h)
                .Subscribe(_ => ViewModel?.RefreshSkins(), ex => Log.Logger.Error(ex, "Refresh skins failed"))
                .DisposeWith(disposables);

            Observable
                .FromEventPattern<RoutedEventArgs>(
                    h => ImportSkinButton.Click += h,
                    h => ImportSkinButton.Click -= h)
                .SelectMany(_ => Observable.FromAsync(HandleBrowseImportAsync))
                .Subscribe(_ => { }, ex => Log.Logger.Error(ex, "Skin import (browse) failed"))
                .DisposeWith(disposables);

            AddHandler(DragDrop.DragOverEvent, OnDragOver);
            AddHandler(DragDrop.DropEvent, OnDrop);
            Disposable.Create(() =>
            {
                RemoveHandler(DragDrop.DragOverEvent, OnDragOver);
                RemoveHandler(DragDrop.DropEvent, OnDrop);
            }).DisposeWith(disposables);
        });
    }

    private async Task HandleResetSkinsClickAsync()
    {
        if (ViewModel is null)
        {
            return;
        }

        var restored = ViewModel.ResetBundledSkins();
        var summary = restored > 0
            ? $"Restored {restored} built-in skin{(restored == 1 ? string.Empty : "s")}."
            : "No built-in skins were found to restore.";

        await MessageDialog.ShowAsync(
            this,
            "Built-in skins reset",
            $"{summary} You may need to restart Aurena for all changes to take effect.");
    }

    private async Task HandleBrowseImportAsync()
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            return;
        }

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import a skin pack",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Aurena skin (*.skin)")
                {
                    Patterns = ["*.skin"]
                }
            ]
        });

        if (files.Count >= 1 && files[0].TryGetLocalPath() is { } path)
        {
            await ImportFromPathAsync(path);
        }
    }

    // Only a single dropped skin pack is offered; anything else leaves the drop effect at None so the cursor
    // shows it can't be dropped here.
    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = TryGetDroppedSkinPath(e) is not null ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    // A synchronous drop handler that hands the import off to a fire-and-forget task (mirrors
    // Playlists.Plugin's PlaylistsView.OnDrop) rather than being async void: the routed-event signature
    // can't be awaited, so ImportFromDropAsync owns the outcome and its own error handling.
    private void OnDrop(object? sender, DragEventArgs e)
    {
        e.Handled = true;
        if (TryGetDroppedSkinPath(e) is { } path)
        {
            _ = ImportFromDropAsync(path);
        }
    }

    // Best-effort import from a drop: the confirm/import/report chain owns its failures here, so a drop
    // can never fault an untracked task — a failure is logged and the drop is simply dropped.
    private async Task ImportFromDropAsync(string path)
    {
        try
        {
            await ImportFromPathAsync(path);
        }
        catch (Exception ex)
        {
            Log.Logger.Error(ex, "Skin import (drop) failed");
        }
    }

    // The single dropped-file skin pack's local path, or null when the payload isn't exactly one .skin file.
    private static string? TryGetDroppedSkinPath(DragEventArgs e)
    {
        if (e.DataTransfer?.TryGetFiles() is not { } items)
        {
            return null;
        }

        var paths = items
            .Select(i => i.TryGetLocalPath())
            .Where(p => p is not null && p.EndsWith(SkinExtension, StringComparison.OrdinalIgnoreCase))
            .ToList();

        return paths.Count == 1 ? paths[0] : null;
    }

    // The shared browse + drop funnel: confirm, import, then report the outcome.
    private async Task ImportFromPathAsync(string path)
    {
        if (ViewModel is null)
        {
            return;
        }

        var name = Path.GetFileNameWithoutExtension(path);
        var confirmed = await MessageDialog.ShowConfirmAsync(
            this, "Import skin", $"Add the skin ‘{name}’? An existing skin with this name will be replaced.");
        if (!confirmed)
        {
            return;
        }

        var result = await ViewModel.ImportSkinAsync(path);
        if (result.Success)
        {
            await MessageDialog.ShowAsync(
                this, "Skin imported", $"‘{result.SkinName}’ was imported and applied.", DialogSeverity.Success);
        }
        else
        {
            await MessageDialog.ShowAsync(
                this, "Import failed", result.ErrorMessage ?? "The skin could not be imported.", DialogSeverity.Error);
        }
    }
}