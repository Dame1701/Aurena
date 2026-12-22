// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Podcast.Plugin.Data.Repository;

namespace Podcast.Plugin.Data;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddDataServices(this IServiceCollection services)
        => services
            .AddDbContext<PodcastContext>()
            .AddScoped<IPodcastRepository, PodcastRepository>()
            .AddUnitOfWork<PodcastContext>()
            .AddDatabaseMigrator<PodcastContext>();
}