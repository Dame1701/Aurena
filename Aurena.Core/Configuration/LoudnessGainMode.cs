// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Aurena.Core.Configuration;

// How the playback loudness stage picks a track's gain. Track/Album force one figure; Auto follows the
// play context — sequential playback keeps album context (album gain), shuffle/repeat levels each track
// independently (track gain).
public enum LoudnessGainMode
{
    Auto = 0,
    Track = 1,
    Album = 2
}
