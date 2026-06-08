// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json.Serialization;
using Audora.Remote.Dtos;

namespace Audora.Remote;

internal record SeekRequest(float Position);

internal record SetVolumeRequest(int Volume);

internal record SetMuteRequest(bool Muted);

[JsonSerializable(typeof(SeekRequest))]
[JsonSerializable(typeof(SetVolumeRequest))]
[JsonSerializable(typeof(SetMuteRequest))]
[JsonSerializable(typeof(PlaybackStateDto))]
[JsonSerializable(typeof(VolumeStateDto))]
[JsonSerializable(typeof(TrackCollectionDto))]
[JsonSerializable(typeof(TrackChangedDto))]
[JsonSerializable(typeof(TrackDto))]
[JsonSerializable(typeof(ThemeStateDto))]
internal partial class RemoteJsonContext : JsonSerializerContext;