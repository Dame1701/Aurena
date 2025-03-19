// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.ViewModels;
using Avalonia;
using Avalonia.Controls;

namespace Audora.Views;

public partial class PlaylistsLibraryManagerView : UserControl
{
    private bool _firstLoad = true;
    
    public PlaylistsLibraryManagerView()
    {
        InitializeComponent();
    }
    
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_firstLoad)
        {
            _firstLoad = false;
            
            if (DataContext is PlaylistLibraryManagerViewModel vm)
            {
                vm.GetPlaylistsFromDb();
            }
        }

        base.OnAttachedToVisualTree(e);
    }
}