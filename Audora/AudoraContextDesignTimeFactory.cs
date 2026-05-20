// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Infrastructure;
using Microsoft.EntityFrameworkCore.Design;

namespace Audora;

public class AudoraContextDesignTimeFactory : IDesignTimeDbContextFactory<AudoraContext>
{
    public AudoraContext CreateDbContext(string[] args)
    {
        return new AudoraContext();
    }
}
