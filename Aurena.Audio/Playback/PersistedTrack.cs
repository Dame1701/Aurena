// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;

namespace Aurena.Audio.Playback;

// A track reconstructed from a persisted "Up Next" row at startup — enough to load and play the one queued
// track, standing alone rather than as a slot in a library collection. It sits at index 0 of the one-track
// collection the restored entry rebuilds, so DiscNumber/Index are the trivial defaults for that slot. It is an
// IFileTrack carrying its MediaPoolId so the routing engine resolves its pool-relative FilePath to an absolute
// path at play time, exactly like a live track (a default pool id leaves an absolute/URL path untouched).
internal sealed record PersistedTrack(
    TrackId Id,
    SourceId SourceId,
    string Name,
    TimeSpan Duration,
    string FilePath,
    int SubsongIndex,
    MediaPoolId MediaPoolId) : IFileTrack
{
    public int Index => 0;

    public int DiscNumber => 0;
}