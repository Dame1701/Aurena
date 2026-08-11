// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System;

namespace Avalonia.Layout;

internal class LayoutContextAdapter(NonVirtualizingLayoutContext nonVirtualizingContext) : VirtualizingLayoutContext
{

    protected override object? LayoutStateCore
    {
        get => nonVirtualizingContext.LayoutState;
        set => nonVirtualizingContext.LayoutState = value;
    }

    protected override Point LayoutOriginCore
    {
        get => default;
        set
        {
            if (value != default)
            {
                throw new InvalidOperationException(
                    "LayoutOrigin must be at (0,0) when RealizationRect is infinite sized.");
            }
        }
    }

    protected override Rect RealizationRectCore()
        => new(Size.Infinity);

    protected override int ItemCountCore()
        => nonVirtualizingContext.Children.Count;

    protected override object GetItemAtCore(int index)
        => nonVirtualizingContext.Children[index];

    protected override Layoutable GetOrCreateElementAtCore(int index, ElementRealizationOptions options)
        => nonVirtualizingContext.Children[index];

    protected override void RecycleElementCore(Layoutable element)
    {
    }
}