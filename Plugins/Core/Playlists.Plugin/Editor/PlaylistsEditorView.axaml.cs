// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using Aurena.UI.Common;
using Aurena.UI.Reactive;
using ReactiveUI.Avalonia;

namespace Playlists.Plugin.Editor;

public partial class PlaylistsEditorView : ReactiveUserControl<PlaylistsEditorViewModel>
{
    public PlaylistsEditorView()
    {
        InitializeComponent();

        this.WhenActivated(disposables =>
        {
            if (ViewModel == null)
            {
                return;
            }

            ViewModel.ConfirmDeletePlaylist = () =>
                MessageDialog.ShowConfirmAsync(
                    this,
                    "Delete Playlist",
                    $"Are you sure you want to delete '{ViewModel.SelectedPlaylist?.Playlist.Name}'?");

            Disposable.Create(() => ViewModel.ConfirmDeletePlaylist = null).DisposeWith(disposables);
        });
    }
}