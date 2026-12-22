// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Tracks;

// The one mapping between the two ways a row is numbered: its place among the tracks (what playback and the
// double-click carry) and its place in the shown items, where a multi-disc album's disc headers take a slot
// of their own (what the ListBox selects). Built once with the items it describes.
internal sealed class ItemIndexMap
{
    private readonly int[] _itemOfTrack;
    private readonly int[] _trackOfItem;

    public ItemIndexMap(IReadOnlyList<object> items)
    {
        _trackOfItem = new int[items.Count];
        var itemOfTrack = new List<int>(items.Count);
        for (var item = 0; item < items.Count; item++)
        {
            if (items[item] is DiscGroupHeaderViewModel)
            {
                _trackOfItem[item] = -1;
                continue;
            }

            _trackOfItem[item] = itemOfTrack.Count;
            itemOfTrack.Add(item);
        }

        _itemOfTrack = [..itemOfTrack];
    }

    // The item holding the track, or -1 when there is no such track.
    public int ItemOf(int trackIndex)
        => trackIndex >= 0 && trackIndex < _itemOfTrack.Length ? _itemOfTrack[trackIndex] : -1;

    // The track at the item, or -1 for a disc header or an item that does not exist.
    public int TrackOf(int itemIndex)
        => itemIndex >= 0 && itemIndex < _trackOfItem.Length ? _trackOfItem[itemIndex] : -1;
}
