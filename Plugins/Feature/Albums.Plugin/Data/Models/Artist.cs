// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Albums.Plugin.Data.Models;

internal sealed class Artist
{
    public Artist(string name)
    {
        Id = ArtistId.Generate();
        Name = name;
    }

#pragma warning disable CS8618
    private Artist()
    {
    }
#pragma warning restore CS8618

    public ArtistId Id { get; init; }
    public string Name { get; set; } = string.Empty;
    public string SortName { get; set; } = string.Empty;
}