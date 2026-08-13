// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Text.Json.Serialization;

namespace Scrobbling.Plugin.Scrobbling;

// Source-generated (de)serialization for the ListenBrainz wire DTOs — the plugin is AOT-compatible, so
// reflection-based System.Text.Json is unavailable.
[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SubmitListensRequest))]
[JsonSerializable(typeof(ValidateTokenResponse))]
internal sealed partial class ScrobblingJsonContext : JsonSerializerContext;
