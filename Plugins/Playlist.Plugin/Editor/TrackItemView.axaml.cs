// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.ReactiveUI;
using Avalonia.VisualTree;

namespace Playlist.Plugin.Editor;

public partial class TrackItemView : ReactiveUserControl<TrackItemViewModel>
{
    public TrackItemView()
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

            if (parentListBox is null || userControl.DataContext is not TrackItemViewModel draggedItem)
            {
                return;
            }

#pragma warning disable CS0618
            var data = new DataObject();
            data.Set("Source", parentListBox);
            data.Set(nameof(TrackItemViewModel), draggedItem);

            await DragDrop.DoDragDrop(e, data, DragDropEffects.Move);
#pragma warning restore CS0618
        }
    }
}