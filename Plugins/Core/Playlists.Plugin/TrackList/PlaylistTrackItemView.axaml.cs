// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.ComponentModel;
using Aurena.UI.Input;
using Aurena.UI.TrackList;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveUI.Avalonia;

namespace Playlists.Plugin.TrackList;

// One row of an open playlist. Its only gesture is the handle's reorder, which the shared gesture drives —
// the row never leaves this list, so it needs none of the platform's drag machinery.
public partial class PlaylistTrackItemView : ReactiveUserControl<PlaylistTrackItemViewModel>
{
    private readonly RowReorderGesture _reorder;

    public PlaylistTrackItemView()
    {
        InitializeComponent();
        _reorder = new RowReorderGesture(this, ReorderHandle);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _reorder.TryBegin(e);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _reorder.Update(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _reorder.Complete(e);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _reorder.Abandon();
    }

    private void OnContextMenuOpening(object? sender, CancelEventArgs e)
    {
        if (sender is ContextMenu menu && DataContext is PlaylistTrackItemViewModel vm
                                       && !TrackContextMenu.Populate(menu, vm.ContextActions))
        {
            e.Cancel = true;
        }
    }
}