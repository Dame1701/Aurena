// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace RemoteWeb.Plugin.Dtos;

public record PlaybackStateDto(
    string State,
    int TrackIndex,
    string? TrackName,
    string? CollectionName,
    string? Artist,
    float Position,
    double? DurationSeconds);