// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.ViewModels;
using Avalonia;
using Avalonia.Controls;

namespace Audora.Views;

public partial class AlbumsPlugin : UserControl
{
    private bool _firstLoad = true;
    
    public AlbumsPlugin()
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
                vm.GetItemsFromDb();
            }
        }

        base.OnAttachedToVisualTree(e);
    }
}