// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.SmartPlaylists;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Tracks;

// The album supplier's anti-corruption mapping: an album's own model projected down to the shared
// TrackFacets contract, one facet per track with the album-level fields denormalized onto each. Shared by
// the live indexer and the retry handler so both produce identical facets.
internal static class AlbumFacetMapper
{
    public const string SourceId = "album";

    public static List<TrackFacets> ToFacets(Models.Album album)
    {
        return album.Tracks.ConvertAll(track => new TrackFacets(
            SourceId,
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