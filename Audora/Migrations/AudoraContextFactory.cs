// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Infrastructure;
using Microsoft.EntityFrameworkCore.Design;

namespace Audora.Migrations;

public class AudoraContextFactory : IDesignTimeDbContextFactory<AudoraContext>
{
    public AudoraContext CreateDbContext(string[] args)
    {
        return new AudoraContext();
    }
}
