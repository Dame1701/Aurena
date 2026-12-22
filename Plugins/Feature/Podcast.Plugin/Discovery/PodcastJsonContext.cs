// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json.Serialization;

namespace Podcast.Plugin.Discovery;

internal sealed record ITunesSearchResponse(
    [property: JsonPropertyName("results")]
    List<ITunesResult>? Results);

internal sealed record ITunesResult(
    [property: JsonPropertyName("collectionName")]
    string? CollectionName,
    [property: JsonPropertyName("artistName")]
    string? ArtistName,
    [property: JsonPropertyName("feedUrl")]
    string? FeedUrl,
    [property: JsonPropertyName("artworkUrl600")]
    string? ArtworkUrl600,
    [property: JsonPropertyName("collectionId")]
    long CollectionId);

internal sealed record PodcastIndexSearchResponse(
    [property: JsonPropertyName("feeds")] List<PodcastIndexFeed>? Feeds);

internal sealed record PodcastIndexFeed(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("title")] string? Title,
    [property: JsonPropertyName("author")] string? Author,
    [property: JsonPropertyName("url")] string? Url,
    [property: JsonPropertyName("image")] string? Image);

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(ITunesSearchResponse))]
[JsonSerializable(typeof(PodcastIndexSearchResponse))]
internal partial class PodcastJsonContext : JsonSerializerContext;