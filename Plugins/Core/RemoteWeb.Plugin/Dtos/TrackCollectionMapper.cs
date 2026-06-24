// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Abstractions;
using Aurena.Core.Models;

namespace RemoteWeb.Plugin.Dtos;

internal static class TrackCollectionMapper
{
    public static TrackCollectionDto ToDto(TrackCollection collection)
    {
        // Artist/Year are capabilities only album-like collections carry; a playlist or podcast feed
        // reports what it has (or the defaults) rather than a base member that used to lie.
        return new TrackCollectionDto(
            collection.CollectionId.ToString(),
            collection.Name,
            (collection as IAttributedCollection)?.Artist ?? string.Empty,
            (collection as IReleasedCollection)?.Year ?? 0,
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