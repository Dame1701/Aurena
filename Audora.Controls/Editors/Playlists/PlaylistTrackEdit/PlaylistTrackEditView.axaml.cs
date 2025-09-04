// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Threading.Tasks;
using Audora.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Audora.Controls.Editors;

public partial class PlaylistTrackEditView : UserControl
{
    public PlaylistTrackEditView()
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
            var parentListBox = userControl.FindAncestorOfType<ListBox>();
            
            if (parentListBox is null || userControl.DataContext is not TrackViewModel draggedItem)
            {
                return;
            }
            
            var data = new DataObject();
            data.Set("Source", parentListBox);
            data.Set(nameof(TrackViewModel), draggedItem);
            
            await DragDrop.DoDragDrop(e, data, DragDropEffects.Move);
        }
    }
}