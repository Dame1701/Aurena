// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json.Serialization;
using RemoteWeb.Plugin.Dtos;

namespace RemoteWeb.Plugin;

internal record SeekRequest(float Position);

// Volume is a float (0-100) like SeekRequest.Position: the web volume bar reports a fractional
// position, and System.Text.Json (source-gen) rejects a fractional number into an int — which
// silently 400'd every volume change. The engine volume is a float anyway.
internal record SetVolumeRequest(float Volume);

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
internal partial class RemoteWebJsonContext : JsonSerializerContext;