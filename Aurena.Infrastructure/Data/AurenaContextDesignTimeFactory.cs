// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore.Design;

namespace Aurena.Infrastructure.Data;

internal class AurenaContextDesignTimeFactory : IDesignTimeDbContextFactory<AurenaContext>
{
    public AurenaContext CreateDbContext(string[] args)
        => new();
}