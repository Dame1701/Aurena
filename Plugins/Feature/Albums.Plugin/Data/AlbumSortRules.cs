// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Models;
using Aurena.Core.MediaLibrary;

namespace Albums.Plugin.Data;

internal enum AlbumSortField
{
    ArtistSortName,
    SortName,
    Year,
    DateAdded
}

// One key in a sort. Only the leading keys follow the user's direction; the tie-breakers always run ascending.
internal readonly record struct AlbumSortStep(AlbumSortField Field, bool FollowsDirection);

// How each sort mode orders albums, written once. The library query orders rows in SQL and the grid re-sorts
// the snapshots it already holds in memory; both read their keys from here so the two cannot disagree about
// what "Artist" or "Album" means, and each only says how to read one field from its own type.
internal static class AlbumSortRules
{
    internal static IReadOnlyList<AlbumSortStep> For(AlbumSortMode mode) => mode switch
    {
        AlbumSortMode.Artist =>
        [
            new(AlbumSortField.ArtistSortName, true), new(AlbumSortField.Year, false),
            new(AlbumSortField.SortName, false)
        ],
        AlbumSortMode.Year => [new(AlbumSortField.Year, true)],
        AlbumSortMode.DateAdded => [new(AlbumSortField.DateAdded, true)],
        _ => [new(AlbumSortField.SortName, true), new(AlbumSortField.Year, false)]
    };

    // The in-memory order of the grid's snapshots. Text keys compare ordinally: the sort names are already
    // folded to lower-case letters and digits, so no culture should reorder them.
    internal static IComparer<AlbumSnapshot> Comparer(AlbumSortMode mode, bool descending)
        => System.Collections.Generic.Comparer<AlbumSnapshot>.Create((x, y) =>
        {
            foreach (var step in For(mode))
            {
                var order = Compare(step.Field, x, y);
                if (order != 0)
                {
                    return step.FollowsDirection && descending ? -order : order;
                }
            }

            return 0;
        });

    private static int Compare(AlbumSortField field, AlbumSnapshot x, AlbumSnapshot y) => field switch
    {
        AlbumSortField.ArtistSortName => string.CompareOrdinal(x.ArtistSortName, y.ArtistSortName),
        AlbumSortField.SortName => string.CompareOrdinal(x.SortName, y.SortName),
        AlbumSortField.Year => x.Year.CompareTo(y.Year),
        _ => x.DateAdded.CompareTo(y.DateAdded)
    };
}
