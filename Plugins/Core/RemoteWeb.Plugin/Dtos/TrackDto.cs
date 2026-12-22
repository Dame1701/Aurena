// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace RemoteWeb.Plugin.Dtos;

public record TrackDto(
    string Id,
    string Name,
    int Index,
    int DiscNumber,
    double DurationSeconds);