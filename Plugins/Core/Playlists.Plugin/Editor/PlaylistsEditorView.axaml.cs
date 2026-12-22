// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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
                    $"Are you sure you want to delete '{ViewModel.SelectedPlaylist?.Name}'?");

            Disposable.Create(() => ViewModel.ConfirmDeletePlaylist = null).DisposeWith(disposables);
        });
    }
}