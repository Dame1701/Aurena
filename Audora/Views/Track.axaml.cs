// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Threading.Tasks;
using Audora.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;

namespace Audora.Views;

public partial class Track : UserControl
{
    public Track()
    {
        InitializeComponent();
    }
    
    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _ = HandlePointerPressedAsync(sender, e);
    }

    private async Task HandlePointerPressedAsync(object? sender, PointerPressedEventArgs e)
    {
        if (sender is UserControl userControl)
        {
            if (userControl.DataContext is not TrackViewModel draggedItem)
            {
                return;
            }
            
            var data = new DataObject();
            data.Set(nameof(TrackViewModel), draggedItem);
            
            await DragDrop.DoDragDrop(e, data, DragDropEffects.Move);
        }
    }
}