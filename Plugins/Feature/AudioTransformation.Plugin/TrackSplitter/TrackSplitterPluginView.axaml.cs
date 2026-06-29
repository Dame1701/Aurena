// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables.Fluent;
using Aurena.UI.Reactive;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using ReactiveUI.Avalonia;

namespace AudioTransformation.Plugin.TrackSplitter;

internal partial class TrackSplitterPluginView : ReactiveUserControl<TrackSplitterPluginViewModel>
{
    private bool _interactionsRegistered;
    private TrackSplitterPluginViewModel? _pluginViewModel;

    public TrackSplitterPluginView()
    {
        InitializeComponent();

        this.WhenActivated(disposables =>
        {
            // Interactions only need registering once — they live on the VM, not the view activation cycle.
            if (_interactionsRegistered || _pluginViewModel == null)
            {
                return;
            }

            _interactionsRegistered = true;

            _pluginViewModel.SplitterViewModel.OpenFileInteraction
                .RegisterHandler(async ctx =>
                {
                    var topLevel = TopLevel.GetTopLevel(this);
                    if (topLevel is null)
                    {
                        ctx.SetOutput(null);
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
                            new FilePickerFileType("All files")
                            {
                                Patterns = ["*"]
                            }
                        ]
                    });

                    ctx.SetOutput(files is [{ } file] ? file.TryGetLocalPath() : null);
                })
                .DisposeWith(disposables);

            _pluginViewModel.SplitterViewModel.SelectOutputFolderInteraction
                .RegisterHandler(async ctx =>
                {
                    var topLevel = TopLevel.GetTopLevel(this);
                    if (topLevel is null)
                    {
                        ctx.SetOutput(null);
                        return;
                    }

                    var startLocation = string.IsNullOrEmpty(ctx.Input)
                        ? null
                        : await topLevel.StorageProvider.TryGetFolderFromPathAsync(ctx.Input);

                    var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                    {
                        Title = "Choose Output Folder",
                        AllowMultiple = false,
                        SuggestedStartLocation = startLocation
                    });

                    ctx.SetOutput(folders is [{ } folder] ? folder.TryGetLocalPath() : null);
                })
                .DisposeWith(disposables);
        });
    }

    // Redirect DataContext from TrackSplitterPluginViewModel to the inner
    // TrackSplitterViewModel so AXAML bindings can use it directly.
    // Store the plugin VM first so WhenActivated can still reach it.
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is TrackSplitterPluginViewModel pluginVm)
        {
            _pluginViewModel = pluginVm;
            DataContext = pluginVm.SplitterViewModel;
        }
    }

    private void OnClearFileClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TrackSplitterViewModel vm)
        {
            vm.ClearFile();
        }
    }
}