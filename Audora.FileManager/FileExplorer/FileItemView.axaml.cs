// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;

namespace Audora.FileManager.FileExplorer;

public partial class FileItemView : UserControl
{
    public FileItemView()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (DataContext is FileItemViewModel vm)
        {
            vm.RequestTagLoad();
        }
    }
}