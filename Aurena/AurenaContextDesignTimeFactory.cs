// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Infrastructure;
using Microsoft.EntityFrameworkCore.Design;

namespace Aurena;

public class AurenaContextDesignTimeFactory : IDesignTimeDbContextFactory<AurenaContext>
{
    public AurenaContext CreateDbContext(string[] args)
    {
        return new AurenaContext();
    }
}