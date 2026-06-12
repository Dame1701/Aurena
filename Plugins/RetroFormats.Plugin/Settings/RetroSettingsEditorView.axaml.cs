// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using Audora.UI.Reactive;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace RetroFormats.Plugin.Settings;

internal partial class RetroSettingsEditorView : ReactiveUserControl<RetroSettingsEditorViewModel>
{
    public RetroSettingsEditorView()
    {
        InitializeComponent();

        this.WhenActivated(disposables =>
        {
            if (ViewModel is null)
            {
                return;
            }

            ViewModel.BrowseHvscRequestedAsync += OnBrowseHvscRequestedAsync;

            Disposable.Create(() => { ViewModel.BrowseHvscRequestedAsync -= OnBrowseHvscRequestedAsync; })
                .DisposeWith(disposables);
        });
    }

    private async Task OnBrowseHvscRequestedAsync()
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            return;
        }

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Select HVSC root directory",
            AllowMultiple = false
        });

        if (folders.Count >= 1 && ViewModel is not null)
        {
            ViewModel.ApplyBrowsedHvscPath(folders[0].Path.LocalPath);
        }
    }
}