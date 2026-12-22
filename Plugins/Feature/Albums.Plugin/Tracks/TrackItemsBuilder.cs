// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Tracks;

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
}
