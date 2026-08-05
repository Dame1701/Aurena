// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Avalonia.Controls;

/// <summary>
///     Provides data for the <see cref="ItemsRepeater.ElementPrepared" /> event.
/// </summary>
public class ItemsRepeaterElementPreparedEventArgs
{
    internal ItemsRepeaterElementPreparedEventArgs(Control element, int index)
    {
        Element = element;
        Index = index;
    }

    /// <summary>
    ///     Gets the prepared element.
    /// </summary>
    public Control Element { get; private set; }

    /// <summary>
    ///     Gets the index of the item the element was prepared for.
    /// </summary>
    public int Index { get; private set; }

    internal void Update(Control element, int index)
    {
        Element = element;
        Index = index;
    }
}