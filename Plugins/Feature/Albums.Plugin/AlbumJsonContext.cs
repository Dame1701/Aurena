// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Text.Json.Serialization;

namespace Albums.Plugin;

// Serialises the plugin's own string lists (an album's genres, the pending-deletes queue). The cover-art vendors'
// responses have a context of their own beside their adapters.
[JsonSerializable(typeof(List<string>))]
internal partial class AlbumJsonContext : JsonSerializerContext;
