// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Avalonia.Layout;
using Avalonia.Logging;

namespace Avalonia.Controls;

internal class RepeaterLayoutContext : VirtualizingLayoutContext
{
    private readonly ItemsRepeater _owner;

    public RepeaterLayoutContext(ItemsRepeater owner)
    {
        _owner = owner;
    }

    protected override Point LayoutOriginCore
    {
        get => _owner.LayoutOrigin;
        set => _owner.LayoutOrigin = value;
    }

    protected override object? LayoutStateCore
    {
        get => _owner.LayoutState;
        set => _owner.LayoutState = value;
    }

    protected override int RecommendedAnchorIndexCore
    {
        get
        {
            var anchorIndex = -1;
            var anchor = _owner.SuggestedAnchor;
            if (anchor != null)
            {
                anchorIndex = _owner.GetElementIndex(anchor);
            }

            return anchorIndex;
        }
    }

    protected override int ItemCountCore()
        => _owner.ItemsSourceView?.Count ?? 0;

    protected override Layoutable GetOrCreateElementAtCore(int index, ElementRealizationOptions options)
        => _owner.GetElementImpl(
            index,
            options.HasFlag(ElementRealizationOptions.ForceCreate),
            options.HasFlag(ElementRealizationOptions.SuppressAutoRecycle));

    protected override object GetItemAtCore(int index)
        => _owner.ItemsSourceView!.GetAt(index)!;

    protected override void RecycleElementCore(Layoutable element)
    {
        Logger.TryGet(LogEventLevel.Verbose, "Repeater")?.Log(this, "RepeaterLayout - RecycleElement: {Index}",
            _owner.GetElementIndex((Control)element));
        _owner.ClearElementImpl((Control)element);
    }

    protected override Rect RealizationRectCore()
        => _owner.RealizationWindow;
}