// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json.Serialization;

namespace MusicPlayer.Infrastructure.Services;

public class AppleITunesSearchResponseDto
{
    [JsonPropertyName("results")] 
    public List<AppleITunesAlbumArtworkDto> Results { get; set; } = [];
}

public record AppleITunesAlbumArtworkDto
{
    [JsonPropertyName("collectionName")]
    public string CollectionName { get; init; } = string.Empty;

    [JsonPropertyName("artistName")]
    public string ArtistName { get; init; } = string.Empty;

    [JsonPropertyName("artworkUrl100")]
    public string ArtworkUrl100 { get; init; } = string.Empty;

    // Computed property to get higher resolution image
    public string ArtworkUrl600 => ArtworkUrl100.Replace("100x100", "600x600");
}