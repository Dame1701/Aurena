// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Remote;

// Opt-in marker a remote search provider implements to declare which of its result types are individual
// tracks that may be queued in the jukebox. The jukebox aggregates these from every provider and scopes
// its search to exactly these types, so a new track-bearing plugin becomes jukebox-queueable just by
// declaring it here — the jukebox stays decoupled from any concrete plugin or result-type string.
public interface IJukeboxTrackSource
{
    // The RemoteSearchResult.Type values from this provider that represent a single queueable track
    // (e.g. "track", "retrotrack") — never a collection-level type.
    IReadOnlyCollection<string> JukeboxTrackTypes { get; }
}