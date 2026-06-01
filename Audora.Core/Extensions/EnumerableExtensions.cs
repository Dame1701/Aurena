// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Core.Extensions;

public static class EnumerableExtensions
{
    public static IOrderedEnumerable<TSource> OrderByDirection<TSource, TKey>(
        this IEnumerable<TSource> source,
        bool descending,
        Func<TSource, TKey> keySelector)
    {
        return descending
            ? source.OrderByDescending(keySelector)
            : source.OrderBy(keySelector);
    }

    public static IOrderedEnumerable<TSource> OrderByDirection<TSource, TKey>(
        this IEnumerable<TSource> source,
        bool descending,
        Func<TSource, TKey> keySelector,
        IComparer<TKey> comparer)
    {
        return descending
            ? source.OrderByDescending(keySelector, comparer)
            : source.OrderBy(keySelector, comparer);
    }
}