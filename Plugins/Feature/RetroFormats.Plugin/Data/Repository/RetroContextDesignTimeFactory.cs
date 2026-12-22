// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.EntityFrameworkCore.Design;

namespace RetroFormats.Plugin.Data.Repository;

internal class RetroContextDesignTimeFactory : IDesignTimeDbContextFactory<RetroContext>
{
    public RetroContext CreateDbContext(string[] args)
        => new();
}