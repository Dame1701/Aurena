// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Playlists.Shared;
using Aurena.UI.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using ReactiveUI.Avalonia;
using Serilog;

namespace Aurena.Playlists.Editor;

public partial class TrackItemView : ReactiveUserControl<TrackItemViewModel>
{
    private const double DragThreshold = 5.0;
    private PointerPressedEventArgs? _pressArgs;
    private Point? _pressPosition;

    public TrackItemView()
    {
        InitializeComponent();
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
        // A smart playlist's tracks can't be reordered (order comes from the query), so don't start a drag.
        if (_pressPosition is null || _pressArgs is null
                                   || this.FindAncestorOfType<ListBox>() is not { } parentListBox
                                   || DataContext is not TrackItemViewModel { IsEditable: true } draggedItem)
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
        item.Set(PlaylistDragFormats.TrackItem, draggedItem);
        // In-process formats never reach the native pasteboard, so on macOS the drag session would
        // have a drag image but zero pasteboard items and AppKit aborts the app. A text format gives
        // the backend one real pasteboard item.
        item.SetText(draggedItem.Name);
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
            Log.Logger.Warning(ex, "Drag-and-drop failed in TrackItemView");
        }
    }

    public void ShowDropBefore()
    {
        DropBeforeIndicator.IsVisible = true;
        DropAfterIndicator.IsVisible = false;
    }

    public void ShowDropAfter()
    {
        DropBeforeIndicator.IsVisible = false;
        DropAfterIndicator.IsVisible = true;
    }

    public void ClearDropIndicator()
    {
        DropBeforeIndicator.IsVisible = false;
        DropAfterIndicator.IsVisible = false;
    }
}