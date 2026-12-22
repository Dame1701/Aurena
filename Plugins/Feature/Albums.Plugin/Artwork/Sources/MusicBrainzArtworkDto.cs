// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json.Serialization;

namespace Albums.Plugin.Artwork.Sources;

internal class MusicBrainzSearchResponseDto
{
    [JsonPropertyName("releases")] public List<MusicBrainzReleaseDto> Releases { get; set; } = [];
}

internal record MusicBrainzReleaseDto
{
    [JsonPropertyName("id")] public string Id { get; init; } = string.Empty;

    [JsonPropertyName("title")] public string Title { get; init; } = string.Empty;

    [JsonPropertyName("artist-credit")] public List<MusicBrainzArtistCreditDto> ArtistCredit { get; init; } = [];
}

internal record MusicBrainzArtistCreditDto
{
    [JsonPropertyName("artist")] public MusicBrainzArtistDto? Artist { get; init; }
}

internal record MusicBrainzArtistDto
{
    [JsonPropertyName("name")] public string Name { get; init; } = string.Empty;
}