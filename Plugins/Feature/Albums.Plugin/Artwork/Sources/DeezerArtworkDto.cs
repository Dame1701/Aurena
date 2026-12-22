// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json.Serialization;

namespace Albums.Plugin.Artwork.Sources;

internal class DeezerSearchResponseDto
{
    [JsonPropertyName("data")] public List<DeezerAlbumDto> Data { get; set; } = [];
}

internal record DeezerAlbumDto
{
    [JsonPropertyName("title")] public string Title { get; init; } = string.Empty;

    [JsonPropertyName("artist")] public DeezerArtistDto? Artist { get; init; }

    [JsonPropertyName("cover_xl")] public string CoverXl { get; init; } = string.Empty;
}

internal record DeezerArtistDto
{
    [JsonPropertyName("name")] public string Name { get; init; } = string.Empty;
}