// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace Aurena.FileManager.FileExplorer;

public partial class FolderItemView : UserControl
{
    public FolderItemView()
    {
        InitializeComponent();
    }

    private void OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is FolderItemViewModel vm)
        {
            vm.NavigateCommand.Execute().Subscribe();
        }
    }

    private void OnContextMenuOpening(object? sender, CancelEventArgs e)
    {
        FolderMarquee.Stop();
        MarqueeTextBlock.OnContextMenuOpened();
        // Freeze background so X11 enter/leave events can't toggle the pointerover style
        // and repaint the window while the popup is compositing on top.
        ItemBorder.Background = Brushes.Transparent;
    }

    private void OnContextMenuClosed(object? sender, RoutedEventArgs e)
    {
        MarqueeTextBlock.OnContextMenuClosed();
        ItemBorder.ClearValue(Border.BackgroundProperty);
    }
}