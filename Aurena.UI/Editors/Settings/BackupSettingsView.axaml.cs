// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Services;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;

namespace Aurena.UI.Editors.Settings;

// The Backups panel's window-level work: the file/folder pickers and the restore confirmation, which need a
// TopLevel the view-model doesn't have. The VM raises an event, this resolves it against a real window, then
// calls back into the VM once the user has chosen. Mirrors RetroSettingsEditorView's view-owns-the-picker split.
internal partial class BackupSettingsView : UserControl
{
    private BackupSettingsViewModel? _viewModel;

    public BackupSettingsView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.RestoreFromFileRequested -= OnRestoreFromFileRequestedAsync;
            _viewModel.RestoreRequested -= OnRestoreRequestedAsync;
            _viewModel.ExportRequested -= OnExportRequestedAsync;
        }

        _viewModel = DataContext as BackupSettingsViewModel;

        if (_viewModel is not null)
        {
            _viewModel.RestoreFromFileRequested += OnRestoreFromFileRequestedAsync;
            _viewModel.RestoreRequested += OnRestoreRequestedAsync;
            _viewModel.ExportRequested += OnExportRequestedAsync;
        }
    }

    private async Task OnRestoreFromFileRequestedAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage)
        {
            return;
        }

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a backup to restore",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Aurena backup")
                {
                    Patterns = ["*.db"]
                }
            ]
        });

        if (files.Count >= 1)
        {
            await RestoreAsync(files[0].Path.LocalPath);
        }
    }

    private Task OnRestoreRequestedAsync(BackupFileInfo info) => RestoreAsync(info.Path);

    private async Task RestoreAsync(string path)
    {
        if (_viewModel is null)
        {
            return;
        }

        var confirmed = await RestoreConfirmDialog.ShowAsync(Path.GetFileName(path));
        if (confirmed is null)
        {
            return;
        }

        if (_viewModel.TryStageRestore(path) && confirmed.RestartNow)
        {
            _viewModel.Restart();
        }
    }

    private async Task OnExportRequestedAsync(BackupFileInfo info)
    {
        if (_viewModel is null || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage)
        {
            return;
        }

        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choose a folder to export the backup into",
            AllowMultiple = false
        });

        if (folders.Count >= 1)
        {
            var destination = Path.Combine(folders[0].Path.LocalPath, Path.GetFileName(info.Path));
            await _viewModel.ExportAsync(info, destination);
        }
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);
}