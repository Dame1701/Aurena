// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json.Serialization;

namespace Album.Plugin.Services.Artwork;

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