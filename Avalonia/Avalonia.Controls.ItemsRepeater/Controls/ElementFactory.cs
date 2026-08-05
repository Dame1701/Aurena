// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Avalonia.Controls;

public abstract class ElementFactory : IElementFactory
{
    public Control Build(object? data)
        => GetElementCore(new ElementFactoryGetArgs
        {
            Data = data
        });

    public Control GetElement(ElementFactoryGetArgs args)
        => GetElementCore(args);

    public bool Match(object? data)
        => true;

    public void RecycleElement(ElementFactoryRecycleArgs args)
    {
        RecycleElementCore(args);
    }

    protected abstract Control GetElementCore(ElementFactoryGetArgs args);
    protected abstract void RecycleElementCore(ElementFactoryRecycleArgs args);
}