// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Podcast.Plugin.Data.Repository;

namespace Podcast.Plugin.Data;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddDataServices(this IServiceCollection services)
    {
        return services
            .AddDbContext<PodcastContext>()
            .AddScoped<IPodcastRepository, PodcastRepository>()
            .AddUnitOfWork<PodcastContext>()
            .AddDatabaseMigrator<PodcastContext>();
    }
}