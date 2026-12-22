// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.EntityFrameworkCore.Design;

namespace Playlists.Plugin.Data.Repository;

public class PlaylistContextDesignTimeFactory : IDesignTimeDbContextFactory<PlaylistContext>
{
    public PlaylistContext CreateDbContext(string[] args)
        => new();
}