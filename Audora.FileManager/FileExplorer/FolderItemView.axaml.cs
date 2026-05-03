// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Controls;
using Avalonia.Input;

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
}