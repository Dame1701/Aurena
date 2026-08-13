// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Microsoft.EntityFrameworkCore.Design;

namespace Scrobbling.Plugin.Data.Repository;

internal class ScrobbleContextDesignTimeFactory : IDesignTimeDbContextFactory<ScrobbleContext>
{
    public ScrobbleContext CreateDbContext(string[] args)
        => new();
}
