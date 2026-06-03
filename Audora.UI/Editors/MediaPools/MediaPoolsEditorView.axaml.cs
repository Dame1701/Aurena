// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using Audora.UI.Common;
using Audora.UI.Reactive;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Audora.UI.Editors;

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
            ViewModel.ConfirmDeleteRequested = async () =>
                await MessageDialog.ShowConfirmAsync(this, "Delete Media Pool?", "Delete Media Pool?");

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