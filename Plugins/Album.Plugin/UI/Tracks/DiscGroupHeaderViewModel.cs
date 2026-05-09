// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI;

namespace Album.Plugin.UI.Tracks;

public class DiscGroupHeaderViewModel(int discNumber) : ReactiveObject
{
    public string Label { get; } = $"Disc {discNumber}";
}