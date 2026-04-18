// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI.Input;
using Avalonia;
using Avalonia.Input;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Album.Plugin.Search;

public partial class SearchTrackResultView : ReactiveUserControl<TrackSearchResultViewModel>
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
            var data = new DataTransfer();
            data.Add(item);
            _ = DragDrop.DoDragDropAsync(args, data, DragDropEffects.Move);
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _pressPosition = null;
        _pressArgs = null;
    }
}