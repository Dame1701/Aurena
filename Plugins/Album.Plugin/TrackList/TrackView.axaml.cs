// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Album.Plugin.TrackList;

public partial class TrackView : UserControl
{
    public TrackView()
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

#pragma warning disable CS0618
            var data = new DataObject();
            data.Set("Source", parentListBox);
            data.Set("AlbumTrack", draggedItem.Track);

            await DragDrop.DoDragDrop(e, data, DragDropEffects.Move);
#pragma warning restore CS0618
        }
    }
}
