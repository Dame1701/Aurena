// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.ReactiveUI;

namespace Playlist.Plugin;

public partial class PlaylistsPluginView : ReactiveUserControl<PlaylistsPluginViewModel>
{
    private bool _firstLoad = true;

    public PlaylistsPluginView()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (!_firstLoad)
        {
            return;
        }

        _firstLoad = false;

        if (DataContext is PlaylistsPluginViewModel vm)
        {
            vm.GetPlaylistsFromDb();
        }

        base.OnAttachedToVisualTree(e);
    }
}