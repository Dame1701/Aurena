// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.ViewModels;
using Avalonia;
using Avalonia.Controls;

namespace Audora.Views;

public partial class MediaPanel : UserControl
{
    public MediaPanel()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (DataContext is IMediaPanelViewModel vm)
        {
            vm.GetItemsFromDb();
        }

        base.OnAttachedToVisualTree(e);
    }
}