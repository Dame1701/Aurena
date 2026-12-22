// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;

namespace Aurena.UI.Extensions;

// ObservableCollection<T> has no bulk vocabulary of its own, so view models historically either
// hand-rolled a Clear()+foreach Add() repopulate or leaned on DynamicData's AddRange (a transitive
// dependency that no project references directly). These give the collection an owned, explicit
// AddRange/ReplaceWith so the intent reads at a glance and the DynamicData reliance goes away.
public static class ObservableCollectionExtensions
{
    public static void AddRange<T>(this ObservableCollection<T> collection, IEnumerable<T> items)
    {
        foreach (var item in items)
        {
            collection.Add(item);
        }
    }

    public static void ReplaceWith<T>(this ObservableCollection<T> collection, IEnumerable<T> items)
    {
        collection.Clear();
        collection.AddRange(items);
    }
}