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
using Avalonia.Platform.Storage;
using ReactiveUI.Avalonia;

namespace Aurena.UI.Editors;

public partial class MediaPoolsEditorView : ReactiveUserControl<MediaPoolsEditorViewModel>
{
    public MediaPoolsEditorView()
    {
        InitializeComponent();

        this.WhenActivated(disposables =>
        {
            if (ViewModel == null)
            {
                return;
            }

            ViewModel.BrowseRequestedAsync += OnBrowseRequestedAsync;
            ViewModel.ValidationFailedAsync += OnValidationFailedAsync;
            ViewModel.ConfirmDeleteRequested = async message =>
                await MessageDialog.ShowConfirmAsync(this, "Delete Media Pool?", message);

            Disposable.Create(() =>
            {
                ViewModel.BrowseRequestedAsync -= OnBrowseRequestedAsync;
                ViewModel.ValidationFailedAsync -= OnValidationFailedAsync;
                ViewModel.ConfirmDeleteRequested = null;
            }).DisposeWith(disposables);
        });
    }

    private async Task OnBrowseRequestedAsync()
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            return;
        }

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Select media pool root path",
            AllowMultiple = false
        });

        if (folders.Count >= 1 && ViewModel is not null)
        {
            ViewModel.ApplyBrowsedPath(folders[0].Path.LocalPath);
        }
    }

    private async Task OnValidationFailedAsync(string message)
    {
        await MessageDialog.ShowAsync(this, "Invalid path", message);
    }
}