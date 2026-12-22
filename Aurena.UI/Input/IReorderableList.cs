// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia.Input;

namespace Aurena.UI.Input;

/// <summary>
///     A list whose rows can be dragged into a new order. Implemented by the list view (album tracks,
///     playlist entries, the play queue) and driven by <see cref="RowReorderGesture" /> on the row, which
///     finds it by walking up from the row it lives on — so a row needs to know nothing about the list it
///     is in beyond that it can be reordered.
/// </summary>
public interface IReorderableList
{
    /// <summary>
    ///     Shows <paramref name="row" /> as picked up. Returns false to refuse the gesture — the list is not
    ///     in a state that can be reordered — in which case no capture is taken and the press goes on to
    ///     mean whatever else it would have.
    /// </summary>
    bool LiftRow(object row);

    /// <summary>Follows the pointer, opening the space where the row in hand would land.</summary>
    void UpdateReorder(PointerEventArgs e);

    /// <summary>Applies the move the preview is showing and puts the rows back to plain.</summary>
    void CommitReorder(object row);

    /// <summary>Puts the rows back with nothing moved.</summary>
    void CancelReorder();
}