// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables;
using System.Reactive.Linq;
using Audora.UI.Common;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.ReactiveUI;
using ReactiveUI;

namespace Audora.UI.Editors;

public partial class MediaPoolsEditorView : ReactiveUserControl<MediaPoolsEditorViewModel>
{
    private bool _initialised;
    
    public MediaPoolsEditorView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        
        this.WhenActivated(disposables =>
        {
            if (_initialised || ViewModel == null)
            {
                return;
            }
            _initialised = true;

            Observable
                .StartAsync(ViewModel.InitialiseAsync)
                .Subscribe(
                    _ => { },
                    ex => Console.WriteLine(ex)
                )
                .DisposeWith(disposables);
        });
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is MediaPoolsEditorViewModel vm)
        {
            vm.BrowseRequestedAsync += OnBrowseRequestedAsync;
            vm.ValidationFailedAsync += OnValidationFailedAsync;
            vm.ConfirmDeleteRequested = async() =>
                await MessageDialog.ShowConfirmAsync(this, "Delete Media Pool?", "Delete Media Pool?");
        }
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

        if (folders.Count >= 1 && DataContext is MediaPoolsEditorViewModel vm)
        {
            vm.ApplyBrowsedPath(folders[0].Path.LocalPath);
        }
    }

    private async Task OnValidationFailedAsync(string message)
    {
        await MessageDialog.ShowAsync(this, "Invalid path", message);
    }
}