// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.ViewModels.Editors;
using Avalonia;
using Avalonia.Controls;

namespace Audora.Controls.Editors;

public partial class PlaylistsEditorView : UserControl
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
                vm.GetPlaylistsFromDb();
            }
        }

        base.OnAttachedToVisualTree(e);
    }
}