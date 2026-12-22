// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json.Serialization;
using RemoteWeb.Plugin.Dtos;

namespace RemoteWeb.Plugin.Sse;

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
[JsonSerializable(typeof(ThemeStateDto))]
public partial class SseJsonContext : JsonSerializerContext;