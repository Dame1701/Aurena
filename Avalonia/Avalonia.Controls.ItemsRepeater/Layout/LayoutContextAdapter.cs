// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System;

namespace Avalonia.Layout;

internal class LayoutContextAdapter : VirtualizingLayoutContext
{
    private readonly NonVirtualizingLayoutContext _nonVirtualizingContext;

    public LayoutContextAdapter(NonVirtualizingLayoutContext nonVirtualizingContext)
    {
        _nonVirtualizingContext = nonVirtualizingContext;
    }

    protected override object? LayoutStateCore
    {
        get => _nonVirtualizingContext.LayoutState;
        set => _nonVirtualizingContext.LayoutState = value;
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
        => _nonVirtualizingContext.Children.Count;

    protected override object GetItemAtCore(int index)
        => _nonVirtualizingContext.Children[index];

    protected override Layoutable GetOrCreateElementAtCore(int index, ElementRealizationOptions options)
        => _nonVirtualizingContext.Children[index];

    protected override void RecycleElementCore(Layoutable element)
    {
    }
}