// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Podcast.Plugin.Data.Models;

internal sealed class ListenState
{
    public string EpisodeGuid { get; set; } = string.Empty;

    public double PositionSeconds { get; set; }

    public bool Played { get; set; }

    public DateTime? LastPlayedAt { get; set; }
}