// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.ReactiveUI;

namespace Album.Plugin;

public partial class AlbumsPluginView : ReactiveUserControl<AlbumsPluginViewModel>
{
    private bool _firstLoad = true;

    public AlbumsPluginView()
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

        if (DataContext is AlbumsPluginViewModel vm)
        {
            vm.GetAlbumsFromDb();
        }

        base.OnAttachedToVisualTree(e);
    }
}