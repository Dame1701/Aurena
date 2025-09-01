// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.ViewModels;
using Avalonia;
using Avalonia.Controls;

namespace Album.Plugin.Views;

public partial class AlbumsPluginView : UserControl
{
    private bool _firstLoad = true;
    
    public AlbumsPluginView()
    {
        InitializeComponent();
    }
    
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_firstLoad)
        {
            _firstLoad = false;
            
            if (DataContext is AlbumsPluginViewModel vm)
            {
                vm.GetAlbumsFromDb();
            }
        }

        base.OnAttachedToVisualTree(e);
    }
}