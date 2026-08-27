// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.ComponentModel;
using Aurena.UI.Input;
using Aurena.UI.TrackList;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Playlists.Plugin.Shared;
using ReactiveUI.Avalonia;

namespace Playlists.Plugin.TrackList;

public partial class PlaylistTrackItemView : ReactiveUserControl<PlaylistTrackItemViewModel>
{
    private const double DragThreshold = 5.0;
    private PointerPressedEventArgs? _pressArgs;
    private Point? _pressPosition;

    public PlaylistTrackItemView()
    {
        InitializeComponent();
    }

    // Builds the row menu from the contributed actions, each with its icon — the shared populate every details
    // track list uses. Cancels an empty menu (a row with no applicable action shows nothing on right-click).
    private void OnContextMenuOpening(object? sender, CancelEventArgs e)
    {
        if (sender is ContextMenu menu && DataContext is PlaylistTrackItemViewModel vm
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
                                   || this.FindAncestorOfType<ListBox>() is not { } parentListBox
                                   || DataContext is not PlaylistTrackItemViewModel draggedItem)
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
        item.Set(PlaylistDragFormats.PlaylistTrackItem, draggedItem);
        // In-process formats never reach the native pasteboard, so on macOS the drag session would
        // have a drag image but zero pasteboard items and AppKit aborts the app. A text format gives
        // the backend one real pasteboard item.
        item.SetText(draggedItem.Track.Name);
        var data = new DataTransfer();
        data.Add(item);

        _ = DragHelper.StartAsync(args, data, nameof(PlaylistTrackItemView));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _pressPosition = null;
        _pressArgs = null;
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