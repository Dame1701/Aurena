// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.EntityFrameworkCore.Design;

namespace Podcast.Plugin.Data.Repository;

internal class PodcastContextDesignTimeFactory : IDesignTimeDbContextFactory<PodcastContext>
{
    public PodcastContext CreateDbContext(string[] args)
        => new();
}