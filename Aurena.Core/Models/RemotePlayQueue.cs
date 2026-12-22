// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Models;

// The play queue a remote client (a Subsonic client such as DSub) saved for cross-device resume, one row per
// user. This is host-level "remote serving" state — the client's own playlist + playback position, echoed back
// verbatim on request — entirely separate from Aurena's "Up Next" queue. TrackIds is the ordered song-id list
// stored as a single newline-joined string (ids never contain newlines), keeping the row self-contained.
public sealed class RemotePlayQueue
{
    public string Username { get; set; } = string.Empty;

    public string TrackIds { get; set; } = string.Empty;

    public string? CurrentTrackId { get; set; }

    public long PositionMs { get; set; }

    public string ChangedBy { get; set; } = string.Empty;

    public DateTime ChangedUtc { get; set; }
}