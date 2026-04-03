// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Album.Plugin.TrackList;

public class DiscGroupHeaderViewModel(int discNumber)
{
    public string Label { get; } = $"Disc {discNumber}";
}
