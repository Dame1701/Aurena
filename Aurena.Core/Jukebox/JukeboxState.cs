// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Aurena.Core.Jukebox;

[MessagePackObject(true)]
public record JukeboxState(
    bool IsActive,
    JukeboxEntry? NowPlaying,
    JukeboxEntry[] Queue);