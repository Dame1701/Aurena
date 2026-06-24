// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Album.Plugin.Tracks;

internal static class TrackItemsBuilder
{
    public static bool IsMultiDisc<T>(IReadOnlyList<T> tracks, Func<T, int> discNumber)
        where T : class
    {
        return tracks.Select(discNumber).Distinct().Count(d => d > 0) > 1;
    }

    public static List<object> Build<T>(IReadOnlyList<T> tracks, Func<T, int> discNumber)
        where T : class
    {
        var items = new List<object>(tracks.Count + 4);

        if (IsMultiDisc(tracks, discNumber))
        {
            var currentDisc = -1;
            foreach (var track in tracks)
            {
                var disc = discNumber(track);
                if (disc != currentDisc)
                {
                    currentDisc = disc;
                    items.Add(new DiscGroupHeaderViewModel(currentDisc));
                }

                items.Add(track);
            }
        }
        else
        {
            items.AddRange(tracks);
        }

        return items;
    }

    public static int TrackIndexToItemIndex(IReadOnlyList<object> items, int trackIndex)
    {
        var trackCount = 0;
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i] is DiscGroupHeaderViewModel)
            {
                continue;
            }

            if (trackCount == trackIndex)
            {
                return i;
            }

            trackCount++;
        }

        return -1;
    }

    public static int ItemIndexToTrackIndex(IReadOnlyList<object> items, int itemIndex)
    {
        if (itemIndex < 0 || itemIndex >= items.Count || items[itemIndex] is DiscGroupHeaderViewModel)
        {
            return -1;
        }

        var trackCount = 0;
        for (var i = 0; i < itemIndex; i++)
        {
            if (items[i] is not DiscGroupHeaderViewModel)
            {
                trackCount++;
            }
        }

        return trackCount;
    }
}