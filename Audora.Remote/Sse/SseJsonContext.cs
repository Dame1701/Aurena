// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json.Serialization;
using Audora.Core.Jukebox;
using Audora.Remote.Dtos;

namespace Audora.Remote.Sse;

public record PlaybackStateChangedDto(string State);

public record AppModeChangedDto(string Mode);

public record PositionChangedDto(float Position, double DurationSeconds);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PlaybackStateChangedDto))]
[JsonSerializable(typeof(AppModeChangedDto))]
[JsonSerializable(typeof(PositionChangedDto))]
[JsonSerializable(typeof(VolumeStateDto))]
[JsonSerializable(typeof(TrackChangedDto))]
[JsonSerializable(typeof(TrackCollectionDto))]
[JsonSerializable(typeof(TrackDto))]
[JsonSerializable(typeof(JukeboxState))]
[JsonSerializable(typeof(ThemeStateDto))]
public partial class SseJsonContext : JsonSerializerContext;
