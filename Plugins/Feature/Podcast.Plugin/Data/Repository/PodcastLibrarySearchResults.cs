// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Podcast.Plugin.Data.Repository;

// The matched feeds + downloaded episodes for a query, which the podcast global-search provider maps to
// unified results. Immutable value rows (no live entity), so nothing tracked escapes the repository scope.
internal sealed record PodcastLibrarySearchResults(
    IReadOnlyList<PodcastFeedHit> Feeds,
    IReadOnlyList<PodcastEpisodeHit> Episodes);

// A subscribed show that matched — opens the feed with no focused episode.
internal sealed record PodcastFeedHit(Guid CollectionId, string Name, string? Artist);

// A downloaded episode that matched — opens its feed focused on the episode. Format is the downloaded
// file's extension (e.g. "MP3"); only downloaded episodes are in the library and so surfaced here.
internal sealed record PodcastEpisodeHit(
    TrackId EpisodeId,
    string Title,
    string Format,
    Guid FeedCollectionId,
    string FeedName);