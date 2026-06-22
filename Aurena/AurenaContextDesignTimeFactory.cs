// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Data;
using Microsoft.EntityFrameworkCore.Design;

namespace Aurena;

internal class AurenaContextDesignTimeFactory : IDesignTimeDbContextFactory<AurenaContext>
{
    public AurenaContext CreateDbContext(string[] args)
    {
        return new AurenaContext();
    }
}