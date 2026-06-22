// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore.Design;

namespace Aurena.Playlists.Data.Repository;

public class PlaylistContextDesignTimeFactory : IDesignTimeDbContextFactory<PlaylistContext>
{
    public PlaylistContext CreateDbContext(string[] args)
    {
        return new PlaylistContext();
    }
}