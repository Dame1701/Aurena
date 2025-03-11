// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.ViewModels;
using Avalonia;
using Avalonia.Controls;

namespace Audora.Views;

public partial class MediaCollectionList : UserControl
{
    public MediaCollectionList()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (DataContext is AlbumListViewModel vm)
        {
            vm.GetAlbumsFromDb();
        }

        base.OnAttachedToVisualTree(e);
    }
}