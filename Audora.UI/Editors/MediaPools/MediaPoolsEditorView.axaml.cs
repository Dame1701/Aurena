// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI.Common;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace Audora.UI.Editors;

public partial class MediaPoolsEditorView : UserControl
{
    private bool _initialized = false;
    
    public MediaPoolsEditorView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        
        Loaded += async (_, __) =>
        {
            if (!_initialized)
            {
                _initialized = true;

                if (DataContext is MediaPoolsEditorViewModel vm)
                {
                    await vm.InitialiseAsync();
                }
            }
        };
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is MediaPoolsEditorViewModel vm)
        {
            vm.BrowseRequested += OnBrowseRequested;
            vm.ValidationFailed += OnValidationFailed;
            vm.ConfirmDeleteRequested = () =>
                MessageDialog.ShowConfirmAsync(this, "Delete Media Pool?", "Delete Media Pool?");
        }
    }

    private async void OnBrowseRequested()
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

        if (folders.Count >= 1 && DataContext is MediaPoolsEditorViewModel vm)
        {
            vm.ApplyBrowsedPath(folders[0].Path.LocalPath);
        }
    }

    private async void OnValidationFailed(string message)
    {
        await MessageDialog.ShowAsync(this, "Invalid path", message);
    }
}