// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.ReactiveUI;

namespace Album.Plugin.Search;

public partial class SearchTrackResultView : ReactiveUserControl<TrackSearchResultViewModel>
{
    private const double DragThreshold = 5.0;
    private Point? _pressPosition;
    private PointerPressedEventArgs? _pressArgs;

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

#pragma warning disable CS0618
            var data = new DataObject();
            data.Set("AlbumTrack", vm.Track);
            _ = DragDrop.DoDragDrop(args, data, DragDropEffects.Move);
#pragma warning restore CS0618
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _pressPosition = null;
        _pressArgs = null;
    }

}
