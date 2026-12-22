// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Input;
using Avalonia.Input;
using ReactiveUI.Avalonia;

namespace Playlists.Plugin.Editor;

// One row of the playlist editor. Its only gesture is the handle's reorder, which the shared gesture
// drives — the row never leaves this list, so it needs none of the platform's drag machinery.
public partial class TrackItemView : ReactiveUserControl<TrackItemViewModel>
{
    private readonly RowReorderGesture _reorder;

    public TrackItemView()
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
}