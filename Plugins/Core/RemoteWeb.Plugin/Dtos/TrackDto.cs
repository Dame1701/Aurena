// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace RemoteWeb.Plugin.Dtos;

public record TrackDto(
    string Id,
    string Name,
    int Index,
    int DiscNumber,
    double DurationSeconds);