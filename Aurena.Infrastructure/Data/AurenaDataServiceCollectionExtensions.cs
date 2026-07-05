// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Aurena.Core;
using Aurena.Core.Reconciliation;
using Aurena.Infrastructure.Data.Reconciliation;
using Aurena.Infrastructure.Data.Repository;
using Aurena.Infrastructure.Data.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Infrastructure.Data;

// Registers the kernel data module: the AurenaContext (MediaPools, ratings, the reconciliation queue)
// and the services over it. The context and its services are internal to Aurena.Infrastructure; the host
// opts in by calling AddAurenaData() and only ever touches the public service interfaces.
public static class AurenaDataServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public void AddAurenaData()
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
                .AddSingleton<IReconciliationQueue, ReconciliationQueue>()
                .AddSingleton<ReconciliationProcessor>()
                .AddHostedService(sp => sp.GetRequiredService<ReconciliationProcessor>())
                .AddHostedService<MediaPoolServiceInitializer>()
                .AddHostedService<DefaultMediaPoolSeeder>()
                .AddHostedService<RatingServiceInitializer>();
        }
    }
}