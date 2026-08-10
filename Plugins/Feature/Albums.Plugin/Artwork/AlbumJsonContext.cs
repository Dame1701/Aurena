// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Text.Json.Serialization;

namespace Albums.Plugin.Artwork;

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(AppleITunesSearchResponseDto))]
[JsonSerializable(typeof(MusicBrainzSearchResponseDto))]
[JsonSerializable(typeof(DeezerSearchResponseDto))]
[JsonSerializable(typeof(List<string>))]
internal partial class AlbumJsonContext : JsonSerializerContext;