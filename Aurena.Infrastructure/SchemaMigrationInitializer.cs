// --------------------------------------------------------------
//  Copyright (c) 2026-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Services;
using Aurena.Infrastructure.Data;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure;

// Runs every module's schema migration in one ordered phase, before any module's hosted service starts
// its data work (backfills, index builds, queue restore). Registered as the first hosted service so that
// boundary holds. Marked ICriticalStartupService: a migration failure aborts startup rather than letting
// the app open against a half-migrated schema. The migrations themselves remain idempotent, so an
// interrupted run simply re-applies on the next launch.
internal sealed class SchemaMigrationInitializer(
    IEnumerable<IDatabaseMigrator> migrators,
    ILogger<SchemaMigrationInitializer> logger) : IHostedService, ICriticalStartupService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        logger.LogInformation("Applying database schema migrations");

        foreach (var migrator in migrators)
        {
            var name = migrator.GetType().Name;
            logger.LogDebug("Migrating {Migrator}", name);
            await migrator.MigrateAsync(cancellationToken);
        }

        logger.LogInformation("Database schema migrations complete");
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
