// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Avalonia.Layout;

internal class WrapItem(int index)
{

    public int Index { get; } = index;

    public UvMeasure? Measure { get; internal set; }

    public UvMeasure? Position { get; internal set; }

    public Layoutable? Element { get; internal set; }
}