// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections;
using System.Collections.Generic;

namespace Avalonia.Layout;

public class VirtualLayoutContextAdapter(VirtualizingLayoutContext virtualizingContext) : NonVirtualizingLayoutContext
{
    private ChildrenCollection? _children;

    protected override object? LayoutStateCore
    {
        get => virtualizingContext.LayoutState;
        set => virtualizingContext.LayoutState = value;
    }

    protected override IReadOnlyList<Layoutable> ChildrenCore =>
        _children ?? (_children = new ChildrenCollection(virtualizingContext));

    private class ChildrenCollection(VirtualizingLayoutContext context) : IReadOnlyList<Layoutable>
    {

        public Layoutable this[int index] => context.GetOrCreateElementAt(index);

        public int Count => context.ItemCount;

        IEnumerator IEnumerable.GetEnumerator()
            => GetEnumerator();

        public IEnumerator<Layoutable> GetEnumerator()
        {
            for (var i = 0; i < Count; ++i)
            {
                yield return this[i];
            }
        }
    }
}