// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Input;
using Avalonia.Controls;
using Avalonia.Input;

namespace Aurena.UI.Common;

// One "Up Next" row. Its only gesture is the handle's reorder, which the shared gesture drives.
public partial class PlayQueueItemView : UserControl
{
    private readonly RowReorderGesture _reorder;

    public PlayQueueItemView()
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