// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore.Design;

namespace Album.Plugin.Data.Repository;

internal class AlbumContextDesignTimeFactory : IDesignTimeDbContextFactory<AlbumContext>
{
    public AlbumContext CreateDbContext(string[] args)
    {
        return new AlbumContext();
    }
}