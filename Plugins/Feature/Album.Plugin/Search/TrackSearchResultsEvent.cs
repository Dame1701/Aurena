// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using Album.Plugin.Data.Models;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;

namespace Album.Plugin.Search;

// A matched track paired with a frozen view of its album. Both fields are deeply immutable: the album is
// frozen to an AlbumSnapshot, and the track is frozen at construction (Freeze()) to a by-value snapshot,
// so no live aggregate or live entity ever rides the bus. The track stays typed on the read-only ITrack
// surface because the search-result row doubles as an in-process drag payload (DataFormat<ITrack>) — it
// must be an ITrack instance, just never the live AlbumTrack.
internal sealed record TrackSearchResult
{
    public TrackSearchResult(ITrack track, AlbumSnapshot album)
    {
        Track = track.Freeze();
        Album = album;
    }

    public ITrack Track { get; }

    public AlbumSnapshot Album { get; }
}

internal sealed record TrackSearchResultsEvent(ImmutableArray<TrackSearchResult> Results) : AppEvent, IDomainEvent;
