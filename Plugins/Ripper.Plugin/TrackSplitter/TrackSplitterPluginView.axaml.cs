// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Ripper.Plugin.TrackSplitter.UI;

namespace Ripper.Plugin.TrackSplitter;

public partial class TrackSplitterPluginView : UserControl
{
    public TrackSplitterPluginView()
    {
        InitializeComponent();
    }

    private async void OnOpenFileClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not TrackSplitterPluginViewModel pluginVm)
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
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        pluginVm.SplitterViewModel.LoadFile(path);

        var window = new TrackSplitterWindow(pluginVm.SplitterViewModel);
        window.Show(topLevel as Avalonia.Controls.Window);
    }
}
