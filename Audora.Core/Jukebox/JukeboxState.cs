// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Audora.Core.Jukebox;

[MessagePackObject(true)]
public record JukeboxState(
    bool IsActive,
    JukeboxEntry? NowPlaying,
    JukeboxEntry[] Queue);
