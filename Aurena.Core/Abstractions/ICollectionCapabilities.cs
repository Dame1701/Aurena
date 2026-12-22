// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Abstractions;

// Capability interfaces for the descriptive facets a TrackCollection *may* carry. They were once fields
// on the TrackCollection base, which forced every collection (playlists, tracker modules) to inherit and
// fake them. Now a collection advertises only what it genuinely has; a polymorphic consumer (remote DTO
// mapper, transport, jukebox) tests for the capability — `(collection as IArtworkCollection)?.ArtworkPath`
// — instead of reading a base member that lied. They live in Core so cross-plugin readers (e.g. the remote
// layer, which cannot reference the Album plugin) can depend on the capability, not the concrete type.

// A collection that has cover artwork on disk. Implemented by Album, PodcastFeed and Playlist.
public interface IArtworkCollection
{
    string? ArtworkPath { get; }
}

// A collection attributed to an artist/author for display. Implemented by Album (album artist) and
// PodcastFeed (feed author).
public interface IAttributedCollection
{
    string Artist { get; }
}

// An album-like release: an attributed collection that also has a release year. Implemented by Album only.
public interface IReleasedCollection : IAttributedCollection
{
    uint Year { get; }
}