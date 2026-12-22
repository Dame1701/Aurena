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
using ReactiveUI.Avalonia;

namespace RetroFormats.Plugin.Library;

internal partial class RetroTrackItemView : ReactiveUserControl<RetroTrackItemViewModel>
{
    private const double DragThreshold = 5.0;
    private PointerPressedEventArgs? _pressArgs;
    private Point? _pressPosition;

    public RetroTrackItemView()
    {
        InitializeComponent();
    }

    // Builds the row menu from the contributed actions, each with its icon — the shared populate every details
    // track list uses. Cancels an empty menu (a subsong with no applicable action shows nothing on right-click).
    private void OnContextMenuOpening(object? sender, CancelEventArgs e)
    {
        if (sender is ContextMenu menu && DataContext is RetroTrackItemViewModel vm
                                       && !TrackContextMenu.Populate(menu, vm.ContextActions))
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
                                   || DataContext is not RetroTrackItemViewModel draggedItem)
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
        item.Set(DragFormats.AlbumTrack, draggedItem.Track);
        // In-process formats never reach the native pasteboard, so on macOS the drag session would
        // have a drag image but zero pasteboard items and AppKit aborts the app. A text format gives
        // the backend one real pasteboard item.
        item.SetText(draggedItem.DisplayName);
        var data = new DataTransfer();
        data.Add(item);

        _ = DragHelper.StartAsync(args, data, nameof(RetroTrackItemView));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _pressPosition = null;
        _pressArgs = null;
    }
}