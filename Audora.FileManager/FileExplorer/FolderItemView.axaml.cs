// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Audora.FileManager.FileExplorer;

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
        MarqueeTextBlock.OnContextMenuOpened();
    }

    private void OnContextMenuClosed(object? sender, RoutedEventArgs e)
    {
        MarqueeTextBlock.OnContextMenuClosed();
    }
}