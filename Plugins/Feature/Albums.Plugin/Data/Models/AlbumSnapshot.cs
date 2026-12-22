// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.TypedIds;

namespace Albums.Plugin.Data.Models;

// Immutable boundary snapshot of an Album: the frozen view the library cache, indexer, grid and
// search results consume, so the live mutable Album never escapes its owning lane onto the bus.
// Extends the play-boundary TrackCollectionSnapshot with the album-specific facts its consumers read
// (Id / ArtistId / DateAdded); the base freezes name, artist, year, genres, artwork path, ordered
// tracks and the capability interfaces. Travels as its TrackCollectionSnapshot base on the album
// domain events — only the Album plugin adds these extras, so it stays internal.
internal sealed class AlbumSnapshot : TrackCollectionSnapshot
{
    private AlbumSnapshot(Album source) : base(source)
    {
        Id = source.Id;
        ArtistId = source.ArtistId;
        DateAdded = source.DateAdded;
        SortName = source.SortName;
        ArtistSortName = source.ArtistRef?.SortName ?? string.Empty;
        Version = source.Version;
        MediaPoolId = source.MediaPoolId;
        DirectoryPath = source.DirectoryPath;
    }

    public AlbumId Id { get; }

    public ArtistId ArtistId { get; }

    public DateTime DateAdded { get; }

    // Optimistic-concurrency token an open editor adopts (TrackListViewModel.OnAlbumUpdated) so its next
    // save checks against the latest row rather than a stale one — mirrors PlaylistSnapshot.
    public Guid Version { get; }

    // Pool + relative directory the album lives under: read off the cached snapshot by the grid item
    // (reveal / artwork import / context info) and by the rescan / delete command handlers.
    public MediaPoolId MediaPoolId { get; }

    public string DirectoryPath { get; }

    // The album's collation key for the grid's title sort (Album.SortName).
    public string SortName { get; }

    // The album artist's collation key for the grid's artist sort (Album.ArtistRef.SortName). ArtistRef is
    // a navigation entity that never crosses onto the bus, so its sort key is flattened onto the snapshot.
    public string ArtistSortName { get; }

    public static AlbumSnapshot From(Album source) => new(source);
}