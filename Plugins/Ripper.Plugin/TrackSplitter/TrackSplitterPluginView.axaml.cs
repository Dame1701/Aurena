// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.ReactiveUI;
using Ripper.Plugin.TrackSplitter.UI;

namespace Ripper.Plugin.TrackSplitter;

public partial class TrackSplitterPluginView : ReactiveUserControl<TrackSplitterPluginViewModel>
{
    public TrackSplitterPluginView()
    {
        InitializeComponent();
    }

    // Redirect DataContext from TrackSplitterPluginViewModel to the inner
    // TrackSplitterViewModel so AXAML bindings can use it directly.
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is TrackSplitterPluginViewModel pluginVm)
        {
            DataContext = pluginVm.SplitterViewModel;
        }
    }

    private async void OnOpenFileClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not TrackSplitterViewModel vm)
        {
            return;
        }

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            return;
        }

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open Audio File",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Audio files")
                {
                    Patterns = ["*.flac", "*.mp3", "*.wav", "*.aiff", "*.ogg", "*.m4a"]
                },
                new FilePickerFileType("All files") { Patterns = ["*"] }
            ]
        });

        if (files is not [{ } file])
        {
            return;
        }

        var path = file.TryGetLocalPath();
        if (!string.IsNullOrEmpty(path))
        {
            vm.LoadFile(path);
        }
    }

    private void OnClearFileClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TrackSplitterViewModel vm)
        {
            vm.ClearFile();
        }
    }

    private async void OnSelectOutputFolderClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not TrackSplitterViewModel vm)
        {
            return;
        }

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            return;
        }

        var startLocation = string.IsNullOrEmpty(vm.OutputFolder)
            ? null
            : await topLevel.StorageProvider.TryGetFolderFromPathAsync(vm.OutputFolder);

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choose Output Folder",
            AllowMultiple = false,
            SuggestedStartLocation = startLocation
        });

        if (folders is [{ } folder])
        {
            var path = folder.TryGetLocalPath();
            if (!string.IsNullOrEmpty(path))
            {
                vm.OutputFolder = path;
            }
        }
    }
}