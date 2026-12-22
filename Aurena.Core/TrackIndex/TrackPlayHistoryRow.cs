// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.TrackIndex;

// Cross-cutting per-track play history in the kernel facet read model, keyed by (SourceId, TrackId) like
// ratings. Written by the kernel play recorder; joined to the facet rows to supply the PlayCount and
// LastPlayed query properties. A Core POCO mapped by the kernel DbContext.
public sealed class TrackPlayHistoryRow
{
    public SourceId SourceId { get; set; }
    public TrackId TrackId { get; set; }
    public int PlayCount { get; set; }
    public DateTime LastPlayedUtc { get; set; }
}