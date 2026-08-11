// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Avalonia.Layout;
using Avalonia.Logging;

namespace Avalonia.Controls;

internal class RepeaterLayoutContext(ItemsRepeater owner) : VirtualizingLayoutContext
{

    protected override Point LayoutOriginCore
    {
        get => owner.LayoutOrigin;
        set => owner.LayoutOrigin = value;
    }

    protected override object? LayoutStateCore
    {
        get => owner.LayoutState;
        set => owner.LayoutState = value;
    }

    protected override int RecommendedAnchorIndexCore
    {
        get
        {
            var anchorIndex = -1;
            var anchor = owner.SuggestedAnchor;
            if (anchor != null)
            {
                anchorIndex = owner.GetElementIndex(anchor);
            }

            return anchorIndex;
        }
    }

    protected override int ItemCountCore()
        => owner.ItemsSourceView?.Count ?? 0;

    protected override Layoutable GetOrCreateElementAtCore(int index, ElementRealizationOptions options)
        => owner.GetElementImpl(
            index,
            options.HasFlag(ElementRealizationOptions.ForceCreate),
            options.HasFlag(ElementRealizationOptions.SuppressAutoRecycle));

    protected override object GetItemAtCore(int index)
        => owner.ItemsSourceView!.GetAt(index)!;

    protected override void RecycleElementCore(Layoutable element)
    {
        Logger.TryGet(LogEventLevel.Verbose, "Repeater")?.Log(this, "RepeaterLayout - RecycleElement: {Index}",
            owner.GetElementIndex((Control)element));
        owner.ClearElementImpl((Control)element);
    }

    protected override Rect RealizationRectCore()
        => owner.RealizationWindow;
}