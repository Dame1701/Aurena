// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.Events;

public enum MediaBrowserViewType
{
    MediaPanels = 1,
    Tracks = 2,

    // The unified global-search results list, shown instead of the tabs' own panels while a global-search
    // query is active. Its query persists across tab switches — search is its own mode, not per-tab.
    GlobalSearch = 4
}