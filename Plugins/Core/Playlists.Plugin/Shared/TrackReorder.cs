// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Playlists.Plugin.Shared;

// The drag-and-drop reorder maths shared by the two track lists (the editor's and the detail view's).
// Both lists drop a row relative to a target row; only how they apply the result differs, so the
// branch-dense "where does it land" logic lives here once instead of being copied per list.
internal static class TrackReorder
{
    // Plans the move of <paramref name="moved"/> relative to <paramref name="target"/> within
    // <paramref name="items"/>. A null target means the row was dropped into empty space → move to the
    // end. NewIndex is the row's final position after removal, so it applies directly via
    // ObservableCollection.Move or a RemoveAt/Insert pair. Returns null when the move is a no-op — the
    // row is missing, dropped onto itself, or already where it would land — so the caller can skip its
    // reindex and save.
    public static (int OldIndex, int NewIndex)? Plan<T>(
        IReadOnlyList<T> items, T moved, T? target, bool insertBefore) where T : class
    {
        var oldIndex = IndexOf(items, moved);
        if (oldIndex < 0)
        {
            return null;
        }

        if (target is null)
        {
            // Dropped in empty space → move to end (a no-op if it is already the last row).
            return oldIndex == items.Count - 1 ? null : (oldIndex, items.Count - 1);
        }

        if (ReferenceEquals(target, moved))
        {
            return null;
        }

        var targetIndex = IndexOf(items, target);
        if (targetIndex < 0)
        {
            return null;
        }

        var insertIndex = insertBefore ? targetIndex : targetIndex + 1;

        // Removing the row first shifts every later position down by one, so a downward move lands one
        // slot earlier than the raw target index.
        if (oldIndex < insertIndex)
        {
            insertIndex--;
        }

        insertIndex = Math.Clamp(insertIndex, 0, items.Count - 1);
        return insertIndex == oldIndex ? null : (oldIndex, insertIndex);
    }

    // Identity match: rows are view models compared by reference, never value-equal, so this avoids
    // depending on a list's default comparer.
    private static int IndexOf<T>(IReadOnlyList<T> items, T item) where T : class
    {
        for (var i = 0; i < items.Count; i++)
        {
            if (ReferenceEquals(items[i], item))
            {
                return i;
            }
        }

        return -1;
    }
}