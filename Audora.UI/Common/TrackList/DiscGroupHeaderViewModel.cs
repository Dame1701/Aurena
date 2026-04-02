// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.UI.Common;

public class DiscGroupHeaderViewModel(int discNumber)
{
    public string Label { get; } = $"Disc {discNumber}";
}
