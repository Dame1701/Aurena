// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroFileGroupHeaderViewModel(string label) : ReactiveObject
{
    public string Label { get; } = label;
}
