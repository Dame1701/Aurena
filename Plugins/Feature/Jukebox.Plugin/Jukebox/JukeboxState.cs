// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------


using System.Collections.Immutable;

namespace Jukebox.Plugin.Jukebox;

internal record JukeboxState(
    bool IsActive,
    JukeboxEntry? NowPlaying,
    ImmutableArray<JukeboxEntry> Queue);