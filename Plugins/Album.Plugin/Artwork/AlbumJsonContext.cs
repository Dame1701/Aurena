// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json.Serialization;

namespace Album.Plugin.Artwork;

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(AppleITunesSearchResponseDto))]
[JsonSerializable(typeof(MusicBrainzSearchResponseDto))]
[JsonSerializable(typeof(DeezerSearchResponseDto))]
[JsonSerializable(typeof(List<string>))]
internal partial class AlbumJsonContext : JsonSerializerContext;
