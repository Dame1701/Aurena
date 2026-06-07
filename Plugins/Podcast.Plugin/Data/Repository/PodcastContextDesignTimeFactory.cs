// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore.Design;

namespace Podcast.Plugin.Data.Repository;

public class PodcastContextDesignTimeFactory : IDesignTimeDbContextFactory<PodcastContext>
{
    public PodcastContext CreateDbContext(string[] args)
    {
        return new PodcastContext();
    }
}
