// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Aurena.UI.Input;

/// <summary>
///     The press-and-move gesture that reorders a row within its list, shared by every reorderable row
///     (album tracks, playlist entries, the play queue) so the behaviour is identical in each.
///     <para>
///         Deliberately not drag-and-drop: the row never leaves its list, so there is nothing for the
///         platform's drag machinery to carry — and on macOS a drag session insists on a pasteboard item,
///         whose icon then trails the cursor over a preview that is already showing exactly what will
///         happen. Plain pointer capture also keeps the gesture working inside a popup, which a native drag
///         session dismisses.
///     </para>
///     <para>
///         Hand it the row and the row's handle; call the four methods from the row's pointer overrides. It
///         finds the list by walking up for an <see cref="IReorderableList" />.
///     </para>
/// </summary>
public sealed class RowReorderGesture(Control row, Control handle)
{
    private IReorderableList? _list;

    /// <summary>Whether this row is currently being reordered.</summary>
    public bool IsActive => _list is not null;

    /// <summary>
    ///     Takes the gesture if the press landed on the handle and the list accepts it, capturing the
    ///     pointer so the rest arrives here even once the row has slid out from under it. Returns false if
    ///     the press was not for reordering, leaving it to mean whatever else it would have.
    /// </summary>
    public bool TryBegin(PointerPressedEventArgs e)
    {
        if (_list is not null
            || !e.GetCurrentPoint(row).Properties.IsLeftButtonPressed
            || !PressedOnHandle(e)
            || row.DataContext is not { } item
            || row.GetVisualAncestors().OfType<IReorderableList>().FirstOrDefault() is not { } list
            || !list.LiftRow(item))
        {
            return false;
        }

        _list = list;
        e.Pointer.Capture(row);
        e.Handled = true;
        return true;
    }

    /// <summary>Moves the opening space to follow the pointer. Ignored when no gesture is running.</summary>
    public void Update(PointerEventArgs e) => _list?.UpdateReorder(e);

    /// <summary>Commits the move on release. Ignored when no gesture is running.</summary>
    public void Complete(PointerReleasedEventArgs e)
    {
        if (_list is not { } list)
        {
            return;
        }

        _list = null;
        e.Pointer.Capture(null);

        if (row.DataContext is { } item)
        {
            list.CommitReorder(item);
        }
        else
        {
            list.CancelReorder();
        }
    }

    /// <summary>
    ///     Drops the gesture with nothing moved — for the row's capture-lost, which fires when something
    ///     else claims the pointer. Ignored when no gesture is running.
    /// </summary>
    public void Abandon()
    {
        if (_list is not { } list)
        {
            return;
        }

        _list = null;
        list.CancelReorder();
    }

    // Only a press on the handle (or the icon inside it) reorders: the rest of a row belongs to whatever
    // the list does with a click, and in the album editor is a form whose cells claim the pointer.
    private bool PressedOnHandle(PointerPressedEventArgs e)
    {
        for (var visual = e.Source as Visual; visual is not null && visual != row; visual = visual.GetVisualParent())
        {
            if (ReferenceEquals(visual, handle))
            {
                return true;
            }
        }

        return false;
    }
}