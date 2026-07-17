// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TrackIndex;
using Aurena.Core.TypedIds;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Tracks;

// The album supplier's anti-corruption mapping: an album's own model projected down to the shared
// TrackFacets contract, one facet per track with the album-level fields denormalized onto each. Shared by
// the live indexer and the retry handler so both produce identical facets.
internal static class AlbumFacetMapper
{
    // The canonical album source id (stable constant Guid) — the single definition every album-owned track
    // and the indexer share.
    public static readonly SourceId Source = (SourceId)new Guid("4acbfecd-1114-4813-afeb-220fc1ab263f");

    public static List<TrackFacets> ToFacets(Models.AlbumSnapshot album)
    {
        return album.OrderedTracks.ConvertAll(track => new TrackFacets(
            Source,
            track.Id,
            track.Name,
            album.Name,
            album.Artist,
            album.ArtistId,
            album.Genres,
            track.Duration,
            album.DateAdded,
            TrackType.Music));
    }
}