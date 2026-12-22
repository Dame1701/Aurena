// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core;

// The one display order for media pools, shared by the media-pool editor and every pool
// picker: the default pool first, then the rest alphabetically (case-insensitive).
public static class MediaPoolSort
{
    public static IEnumerable<T> InDisplayOrder<T>(this IEnumerable<T> pools)
        where T : IMediaPoolSortable
    {
        return pools
            .OrderByDescending(pool => pool.IsDefault)
            .ThenBy(pool => pool.Name, StringComparer.CurrentCultureIgnoreCase);
    }
}