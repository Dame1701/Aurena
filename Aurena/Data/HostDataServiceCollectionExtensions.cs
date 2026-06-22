// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Aurena.Core;
using Aurena.Core.Reconciliation;
using Aurena.Data.Reconciliation;
using Aurena.Data.Repository;
using Aurena.Data.Services;
using Aurena.Data.SmartPlaylists;
using Aurena.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Data;

// Registers the host's own data module: the AurenaContext (MediaPools, ratings, the smart-playlist track
// index, play history, the reconciliation queue) and the services over it. These are host-owned, not the
// shared infrastructure seam, so they live here in the host rather than in Aurena.Infrastructure where
// every plugin would see them.
public static class HostDataServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public void AddHostData()
        {
            services
                .AddSingleton(new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                })
                .AddHttpClient()
                .AddDbContext<AurenaContext>()
                .AddUnitOfWork<AurenaContext>()
                .AddDatabaseMigrator<AurenaContext>()
                // Runs every module's schema migration before any module's data work starts.
                .AddSchemaMigrations()
                .AddScoped<IMediaPoolRepository, MediaPoolRepository>()
                .AddSingleton<IMediaPoolService, MediaPoolService>()
                .AddSingleton<IRatingService, RatingService>()
                .AddSmartPlaylists()
                .AddSingleton<IReconciliationQueue, ReconciliationQueue>()
                .AddSingleton<ReconciliationProcessor>()
                .AddHostedService(sp => sp.GetRequiredService<ReconciliationProcessor>())
                .AddHostedService<MediaPoolServiceInitializer>()
                .AddHostedService<RatingServiceInitializer>();
        }
    }
}
