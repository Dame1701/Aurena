// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.EntityFrameworkCore.Design;

namespace Albums.Plugin.Data.Repository;

internal class AlbumContextDesignTimeFactory : IDesignTimeDbContextFactory<AlbumContext>
{
    public AlbumContext CreateDbContext(string[] args)
        => new();
}