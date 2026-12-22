// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.EntityFrameworkCore.Design;

namespace Aurena.Infrastructure.Data;

internal class AurenaContextDesignTimeFactory : IDesignTimeDbContextFactory<AurenaContext>
{
    public AurenaContext CreateDbContext(string[] args)
        => new();
}