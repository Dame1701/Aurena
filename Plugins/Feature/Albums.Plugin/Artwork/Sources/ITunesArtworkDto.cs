// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json.Serialization;

namespace Albums.Plugin.Artwork.Sources;

internal class AppleITunesSearchResponseDto
{
    [JsonPropertyName("results")] public List<AppleITunesAlbumArtworkDto> Results { get; set; } = [];
}

internal record AppleITunesAlbumArtworkDto
{
    [JsonPropertyName("collectionName")] public string CollectionName { get; init; } = string.Empty;

    [JsonPropertyName("artistName")] public string ArtistName { get; init; } = string.Empty;

    [JsonPropertyName("artworkUrl100")] public string ArtworkUrl100 { get; init; } = string.Empty;

    // Computed property to get higher resolution image
    public string ArtworkUrl600 => ArtworkUrl100.Replace("100x100", "600x600");
}