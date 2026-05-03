// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Audora.FileManager.FileExplorer;

public partial class FileExplorerView : UserControl
{
    public FileExplorerView()
    {
        InitializeComponent();
    }

    private void OnBreadcrumbClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: BreadcrumbItem item } && DataContext is FileExplorerViewModel vm)
        {
            vm.NavigateToBreadcrumb(item);
        }
    }
}