// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore.Design;

namespace Jukebox.Plugin.Data.Repository;

internal class JukeboxContextDesignTimeFactory : IDesignTimeDbContextFactory<JukeboxContext>
{
    public JukeboxContext CreateDbContext(string[] args)
    {
        return new JukeboxContext();
    }
}