// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Tracks;

// What a file actually is, asked of whatever can open it. The track info dialog depends on this rather than
// on GStreamer, so it can be driven without a media framework.
internal interface IAudioFileProbe
{
    // Synchronous and potentially slow, so callers run it off their own thread. Null when the file could not
    // be read.
    TrackFileInfo? Probe(string filePath);
}
