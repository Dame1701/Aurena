// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.ViewModels.MediaPlugins;
using Avalonia;
using Avalonia.Controls;

namespace Audora.Views.MediaPlugins;

public partial class PlaylistsPluginView : UserControl
{
    private bool _firstLoad = true;
    
    public PlaylistsPluginView()
    {
        InitializeComponent();
    }
    
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_firstLoad)
        {
            _firstLoad = false;
            
            if (DataContext is PlaylistsPluginViewModel vm)
            {
                vm.GetPlaylistsFromDb();
            }
        }

        base.OnAttachedToVisualTree(e);
    }
}