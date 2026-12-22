// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.TrackIndex;

// The published language a track-owning plugin maps its own model down to and pushes into the
// track-facet index via ITrackIndex. Deliberately small and stable: the only type shared across the
// plugin boundary for smart-playlist querying. A plugin translates its rich model into this shape on
// its own side (the anti-corruption boundary lives with the supplier); the index never sees the
// plugin's model.
//
// ArtistName is the denormalised display/query value; ArtistId is the stable source key alongside it, so
// a future artist rename can re-sync the affected index rows by id (set-based, no album re-push) instead
// of matching on the name that just changed. Sources without an artist table (retro, podcast) leave
// ArtistId as the default Empty.
public sealed record TrackFacets(
    SourceId SourceId,
    TrackId TrackId,
    string Name,
    string AlbumName,
    string ArtistName,
    ArtistId ArtistId,
    IReadOnlyList<string> Genres,
    TimeSpan Duration,
    DateTime DateAddedUtc,
    TrackType TrackType);

// What kind of track a facet row describes, so queries can filter by media type. Extended as further
// sources (retro, podcast) start pushing facets.
public enum TrackType
{
    Music,
    Module,
    Sid,
    Podcast
}