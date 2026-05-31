// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json.Serialization;

namespace Audora.Playlists.AudioMuse;

[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ChatPlaylistRequest))]
[JsonSerializable(typeof(ChatPlaylistResponse))]
internal partial class AudioMuseJsonContext : JsonSerializerContext;
