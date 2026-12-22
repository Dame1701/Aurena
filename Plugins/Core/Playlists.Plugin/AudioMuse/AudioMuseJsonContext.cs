// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json.Serialization;

namespace Playlists.Plugin.AudioMuse;

[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ChatPlaylistRequest))]
[JsonSerializable(typeof(ChatPlaylistResponse))]
internal partial class AudioMuseJsonContext : JsonSerializerContext;