// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.ComponentModel;
using Aurena.UI.Input;
using Aurena.UI.TrackList;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ReactiveUI.Avalonia;

namespace Albums.Plugin.Tracks;

internal partial class TrackView : ReactiveUserControl<TrackViewModel>
{
    private const double DragThreshold = 5.0;

    // Reordering is the handle's gesture, driven by the shared pointer-capture helper. Handing the track
    // to another list (below) is a real drag: it crosses controls, so it keeps the platform's machinery.
    private readonly RowReorderGesture _reorder;

    private PointerPressedEventArgs? _pressArgs;
    private Point? _pressPosition;

    public TrackView()
    {
        InitializeComponent();
        _reorder = new RowReorderGesture(this, ReorderHandle);

        // handledEventsToo: an edit-mode row's keys arrive from the focused cell editor, and a TextBox
        // may already have marked the arrow key handled for caret movement.
        AddHandler(KeyDownEvent, OnRowKeyDown, RoutingStrategies.Bubble, true);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_reorder.TryBegin(e) || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _pressPosition = e.GetPosition(this);
        _pressArgs = e;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        if (_reorder.IsActive)
        {
            _reorder.Update(e);
            return;
        }

        if (_pressPosition is null || _pressArgs is null || DataContext is not TrackViewModel draggedItem)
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
        ClearPress();

        // While editing, the row is a form — pressing a cell opens its editor — so the only gesture it
        // offers is the handle's reorder, handled above.
        if (draggedItem.IsEditMode)
        {
            return;
        }

        var item = new DataTransferItem();
        item.Set(DragFormats.AlbumTrack, draggedItem.Track);
        // In-process formats never reach the native pasteboard, so on macOS the drag session would
        // have a drag image but zero pasteboard items and AppKit aborts the app. A text format gives
        // the backend one real pasteboard item.
        item.SetText(draggedItem.Track.Name);
        var data = new DataTransfer();
        data.Add(item);

        _ = DragHelper.StartAsync(args, data, nameof(TrackView));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _reorder.Complete(e);
        ClearPress();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _reorder.Abandon();
    }

    private void OnContextMenuOpening(object? sender, CancelEventArgs e)
    {
        if (sender is not ContextMenu menu || DataContext is not TrackViewModel vm)
        {
            return;
        }

        if (!TrackContextMenu.Populate(menu, vm.ContextActions))
        {
            e.Cancel = true;
        }
    }

    // Keyboard equivalent of dragging the handle — no pointer, no drag, so without this a keyboard-only
    // user could not reorder at all once the move buttons went.
    private void OnRowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.Alt || DataContext is not TrackViewModel vm || !vm.IsEditMode)
        {
            return;
        }

        var command = e.Key switch
        {
            Key.Up => vm.MoveUpCommand,
            Key.Down => vm.MoveDownCommand,
            _ => null
        };

        if (command?.CanExecute(null) is not true)
        {
            return;
        }

        command.Execute(null);
        e.Handled = true;
    }

    private void ClearPress()
    {
        _pressPosition = null;
        _pressArgs = null;
    }
}