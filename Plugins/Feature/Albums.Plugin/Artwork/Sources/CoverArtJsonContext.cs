// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Text.Json.Serialization;

namespace Albums.Plugin.Artwork.Sources;

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(AppleITunesSearchResponseDto))]
[JsonSerializable(typeof(MusicBrainzSearchResponseDto))]
[JsonSerializable(typeof(DeezerSearchResponseDto))]
internal partial class CoverArtJsonContext : JsonSerializerContext;
