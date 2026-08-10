// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Text.Json.Serialization;
using Albums.Plugin.Data.Models;

namespace Albums.Plugin.Metadata;

[JsonSourceGenerationOptions(WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(TrackSidecar))]
[JsonSerializable(typeof(AlbumSidecar))]
internal partial class SidecarJsonContext : JsonSerializerContext;