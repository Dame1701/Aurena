// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json.Serialization;
using Aurena.Core.SmartPlaylists;

namespace Playlists.Plugin.SmartPlaylists;

// Source-generated (de)serialisation for the smart-playlist definition persisted on a playlist. The
// query AST is polymorphic (QueryNode/QueryValue carry their JsonDerivedType attributes), so the
// generator emits the discriminated metadata too.
[JsonSerializable(typeof(SmartPlaylistDefinition))]
internal partial class SmartPlaylistJsonContext : JsonSerializerContext;