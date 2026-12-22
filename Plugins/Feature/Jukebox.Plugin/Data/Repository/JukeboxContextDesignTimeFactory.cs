// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.EntityFrameworkCore.Design;

namespace Jukebox.Plugin.Data.Repository;

internal class JukeboxContextDesignTimeFactory : IDesignTimeDbContextFactory<JukeboxContext>
{
    public JukeboxContext CreateDbContext(string[] args)
        => new();
}