// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;

namespace Audora.Remote.Dtos;

internal static class TrackCollectionMapper
{
    public static TrackCollectionDto ToDto(TrackCollection collection)
    {
        return new TrackCollectionDto(
            collection.CollectionId.ToString(),
            collection.Name,
            collection.Artist,
            collection.Year,
            $"/api/artwork/{collection.CollectionId}",
            collection.OrderedTracks
                .Select(t => new TrackDto(t.Id.ToString(), t.Name, t.Index, t.DiscNumber, t.Duration.TotalSeconds))
                .ToArray());
    }

    public static TrackChangedDto ToTrackChangedDto(TrackCollection collection, int trackIndex)
    {
        return new TrackChangedDto(ToDto(collection), trackIndex);
    }
}
