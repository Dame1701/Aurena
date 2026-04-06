// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI.Common;
using Avalonia;
using Avalonia.ReactiveUI;

namespace Playlist.Plugin.Editor;

public partial class PlaylistsEditorView : ReactiveUserControl<PlaylistsEditorViewModel>
{
    private bool _firstLoad = true;

    public PlaylistsEditorView()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_firstLoad)
        {
            _firstLoad = false;

            if (DataContext is PlaylistsEditorViewModel vm)
            {
                vm.ConfirmDeletePlaylist = () =>
                    MessageDialog.ShowConfirmAsync(this, "Delete Playlist",
                        $"Are you sure you want to delete '{vm.SelectedPlaylist?.Playlist.Name}'?");

                vm.GetPlaylistsFromDb();
            }
        }

        base.OnAttachedToVisualTree(e);
    }
}