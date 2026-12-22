// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.UI.Input;

/// <summary>One row as a reorder decision sees it: where it sits, and whether it is a position at all.</summary>
/// <param name="Index">The row's index in the list.</param>
/// <param name="Top">Its top edge, in the list's coordinates.</param>
/// <param name="Height">Its height.</param>
/// <param name="CanDrop">
///     False for a row that is not a position of its own — a group header, a separator — which belongs to
///     the group that follows it.
/// </param>
public readonly record struct ReorderRow(int Index, double Top, double Height, bool CanDrop = true);

/// <summary>Where a row would land: beside the row at <see cref="Index" />, on the given side.</summary>
public readonly record struct ReorderPosition(int Index, bool InsertBefore)
{
    /// <summary>
    ///     The index the dragged row would be inserted *before*, in the list as it stands — so for a row at
    ///     <c>draggedIndex</c>, both <c>draggedIndex</c> and <c>draggedIndex + 1</c> mean "stays put".
    /// </summary>
    public int Gap => InsertBefore ? Index : Index + 1;
}

/// <summary>
///     The arithmetic behind a reorder drag, kept apart from the controls it drives so it can be reasoned
///     about — and tested — on its own. Every one of these decisions has been a bug at least once: which row
///     the pointer is over, which side of it, and how far each row has to move to open the space.
/// </summary>
public static class ListReorderGeometry
{
    // How far past a row's midpoint the pointer must travel before the answer flips. A bare midpoint is a
    // hair-trigger: a pointer resting on one changes its mind on the smallest movement, and every change is
    // a space opening or closing.
    private const double MidpointDeadZoneFraction = 0.15;

    /// <summary>
    ///     Which row the pointer is over and which side of it, or null when it is over none of them (above
    ///     the first, below the last), in which case the position already being shown still stands.
    ///     <para>
    ///         Decide from the rows' <em>layout</em> geometry, never from where they are currently drawn: the
    ///         preview slides them, and mid-slide their drawn midpoints travel under a still pointer.
    ///     </para>
    /// </summary>
    /// <param name="rows">The rows to consider, by layout position.</param>
    /// <param name="pointerY">The pointer, in the same coordinates as the rows' tops.</param>
    /// <param name="currentGap">
    ///     The gap being shown, which the answer holds onto until the pointer is decisively past a midpoint.
    /// </param>
    public static ReorderPosition? Resolve(IReadOnlyList<ReorderRow> rows, double pointerY, int currentGap)
    {
        foreach (var row in rows)
        {
            if (pointerY < row.Top || pointerY >= row.Top + row.Height)
            {
                continue;
            }

            return row.CanDrop
                ? new ReorderPosition(row.Index, InsertsBefore(row, pointerY, currentGap))
                : NearestDroppable(rows, row.Index);
        }

        return null;
    }

    /// <summary>
    ///     How far a row that is not the one in hand has to move: rows between the dragged row and the gap
    ///     step aside by exactly the height of the space being opened, and every other row stays put.
    /// </summary>
    public static double RowOffset(int index, int draggedIndex, int gap, double gapHeight)
    {
        if (index > draggedIndex && index < gap)
        {
            // Dragged downwards past this row: it slides up into the space being vacated.
            return -gapHeight;
        }

        return index >= gap && index < draggedIndex ? gapHeight : 0;
    }

    /// <summary>
    ///     How far the row in hand has to move to land in the space: the combined height of the rows it
    ///     jumps, which is exactly what those rows give up between them. Summed rather than multiplied out,
    ///     because rows are not all the same height — a disc header is not a track.
    /// </summary>
    public static double DraggedOffset(IReadOnlyList<ReorderRow> rows, int draggedIndex, int gap)
    {
        var offset = 0.0;

        foreach (var row in rows)
        {
            if (row.Index > draggedIndex && row.Index < gap)
            {
                offset += row.Height;
            }
            else if (row.Index >= gap && row.Index < draggedIndex)
            {
                offset -= row.Height;
            }
        }

        return offset;
    }

    private static bool InsertsBefore(ReorderRow row, double pointerY, int currentGap)
    {
        var midpoint = row.Top + (row.Height / 2);
        var deadZone = row.Height * MidpointDeadZoneFraction;

        if (currentGap == row.Index)
        {
            // Already dropping before this row — hold that until the pointer is past the midpoint.
            return pointerY < midpoint + deadZone;
        }

        if (currentGap == row.Index + 1)
        {
            // Already dropping after it — hold that until the pointer is back above the midpoint.
            return pointerY < midpoint - deadZone;
        }

        return pointerY < midpoint;
    }

    // A row that is not a position of its own belongs to the group it heads, so the drop goes before the
    // first real row after it — or, for a trailing one with nothing after it, after the last real row.
    private static ReorderPosition? NearestDroppable(IReadOnlyList<ReorderRow> rows, int index)
    {
        foreach (var row in rows)
        {
            if (row.CanDrop && row.Index > index)
            {
                return new ReorderPosition(row.Index, true);
            }
        }

        ReorderPosition? previous = null;
        foreach (var row in rows)
        {
            if (row.CanDrop && row.Index < index)
            {
                previous = new ReorderPosition(row.Index, false);
            }
        }

        return previous;
    }
}