// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore.Design;

namespace RetroFormats.Plugin.Data.Repository;

internal class RetroContextDesignTimeFactory : IDesignTimeDbContextFactory<RetroContext>
{
    public RetroContext CreateDbContext(string[] args)
    {
        return new RetroContext();
    }
}