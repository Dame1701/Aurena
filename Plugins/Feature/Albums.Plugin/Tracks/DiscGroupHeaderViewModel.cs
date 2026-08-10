// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using ReactiveUI;

namespace Albums.Plugin.Tracks;

internal class DiscGroupHeaderViewModel(int discNumber) : ReactiveObject
{
    public string Label { get; } = $"Disc {discNumber}";
}