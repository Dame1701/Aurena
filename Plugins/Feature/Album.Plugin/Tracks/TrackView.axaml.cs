// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel;
using Aurena.UI.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using ReactiveUI.Avalonia;
using Serilog;

namespace Album.Plugin.Tracks;

internal partial class TrackView : ReactiveUserControl<TrackViewModel>
{
    private const double DragThreshold = 5.0;
    private PointerPressedEventArgs? _pressArgs;
    private Point? _pressPosition;

    public TrackView()
    {
        InitializeComponent();
    }

    private void OnContextMenuOpening(object? sender, CancelEventArgs e)
    {
        if (sender is not ContextMenu menu || DataContext is not TrackViewModel vm)
        {
            return;
        }

        menu.Items.Clear();
        foreach (var action in vm.ContextActions)
        {
            menu.Items.Add(new MenuItem
            {
                Header = action.Label,
                Command = action.Command
            });
        }

        if (menu.Items.Count == 0)
        {
            e.Cancel = true;
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _pressPosition = e.GetPosition(this);
            _pressArgs = e;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_pressPosition is null || _pressArgs is null
                                   || this.FindAncestorOfType<ListBox>() is not { } parentListBox
                                   || DataContext is not TrackViewModel draggedItem)
        {
            return;
        }

        var pos = e.GetPosition(this);
        if (Math.Abs(pos.X - _pressPosition.Value.X) <= DragThreshold
            && Math.Abs(pos.Y - _pressPosition.Value.Y) <= DragThreshold)
        {
            return;
        }

        var args = _pressArgs;
        _pressPosition = null;
        _pressArgs = null;

        var item = new DataTransferItem();
        item.Set(DragFormats.Source, parentListBox);
        item.Set(DragFormats.AlbumTrack, draggedItem.Track);
        // In-process formats never reach the native pasteboard, so on macOS the drag session would
        // have a drag image but zero pasteboard items and AppKit aborts the app. A text format gives
        // the backend one real pasteboard item.
        item.SetText(draggedItem.Track.Name);
        var data = new DataTransfer();
        data.Add(item);

        _ = StartDragAsync(args, data);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _pressPosition = null;
        _pressArgs = null;
    }

    private static async Task StartDragAsync(PointerPressedEventArgs args, DataTransfer data)
    {
        try
        {
            await DragDrop.DoDragDropAsync(args, data, DragDropEffects.Move);
        }
        catch (Exception ex)
        {
            Log.Logger.Warning(ex, "Drag-and-drop failed in TrackView");
        }
    }
}