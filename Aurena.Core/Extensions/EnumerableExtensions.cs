// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Extensions;

public static class EnumerableExtensions
{
    public static IOrderedEnumerable<TSource> OrderByDirection<TSource, TKey>(
        this IEnumerable<TSource> source,
        bool descending,
        Func<TSource, TKey> keySelector)
        => descending
            ? source.OrderByDescending(keySelector)
            : source.OrderBy(keySelector);

    public static IOrderedEnumerable<TSource> OrderByDirection<TSource, TKey>(
        this IEnumerable<TSource> source,
        bool descending,
        Func<TSource, TKey> keySelector,
        IComparer<TKey> comparer)
        => descending
            ? source.OrderByDescending(keySelector, comparer)
            : source.OrderBy(keySelector, comparer);
}