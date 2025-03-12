// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.ViewModels;
using Avalonia;
using Avalonia.Controls;

namespace Audora.Views;

public partial class MediaPlugin : UserControl
{
    public MediaPlugin()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (DataContext is IMediaPluginViewModel vm)
        {
            vm.GetItemsFromDb();
        }

        base.OnAttachedToVisualTree(e);
    }
}