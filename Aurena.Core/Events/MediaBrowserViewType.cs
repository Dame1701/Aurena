// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

public enum MediaBrowserViewType
{
    MediaPanels = 1,
    Tracks = 2,

    // The unified global-search results list, shown instead of the tabs' own panels while a global-search
    // query is active. Its query persists across tab switches — search is its own mode, not per-tab.
    GlobalSearch = 4
}