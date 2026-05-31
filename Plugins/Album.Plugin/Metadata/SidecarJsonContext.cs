// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json.Serialization;
using Album.Plugin.Data.Models;

namespace Album.Plugin.Metadata;

[JsonSourceGenerationOptions(WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(TrackSidecar))]
[JsonSerializable(typeof(AlbumSidecar))]
internal partial class SidecarJsonContext : JsonSerializerContext;
