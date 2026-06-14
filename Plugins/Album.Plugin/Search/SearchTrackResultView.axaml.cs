// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI.Input;
using Avalonia;
using Avalonia.Input;
using ReactiveUI.Avalonia;
using Serilog;

namespace Album.Plugin.Search;

internal partial class SearchTrackResultView : ReactiveUserControl<TrackSearchResultViewModel>
{
    private const double DragThreshold = 5.0;
    private PointerPressedEventArgs? _pressArgs;
    private Point? _pressPosition;

    public SearchTrackResultView()
    {
        InitializeComponent();
        Tapped += OnTapped;
    }

    private void OnTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is TrackSearchResultViewModel vm)
        {
            vm.NavigateToAlbumCommand.Execute(null);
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
        if (_pressPosition is null || _pressArgs is null || DataContext is not TrackSearchResultViewModel vm)
        {
            return;
        }

        var pos = e.GetPosition(this);
        var dx = Math.Abs(pos.X - _pressPosition.Value.X);
        var dy = Math.Abs(pos.Y - _pressPosition.Value.Y);

        if (dx > DragThreshold || dy > DragThreshold)
        {
            var args = _pressArgs;
            _pressPosition = null;
            _pressArgs = null;

            var item = new DataTransferItem();
            item.Set(DragFormats.AlbumTrack, vm.Track);
            // A native text format so macOS has a pasteboard item for the drag image (in-process
            // formats don't reach the pasteboard, and an empty one crashes AppKit).
            item.SetText(vm.Track.Name);
            var data = new DataTransfer();
            data.Add(item);

            _ = StartDragAsync(args, data);
        }
    }

    private static async Task StartDragAsync(PointerPressedEventArgs args, DataTransfer data)
    {
        try
        {
            await DragDrop.DoDragDropAsync(args, data, DragDropEffects.Move);
        }
        catch (Exception ex)
        {
            Log.Logger.Warning(ex, "Drag-and-drop failed in SearchTrackResultView");
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _pressPosition = null;
        _pressArgs = null;
    }
}