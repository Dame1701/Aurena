// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.EntityFrameworkCore.Design;

namespace Scrobbling.Plugin.Data.Repository;

internal class ScrobbleContextDesignTimeFactory : IDesignTimeDbContextFactory<ScrobbleContext>
{
    public ScrobbleContext CreateDbContext(string[] args)
        => new();
}