// --------------------------------------------------------------
//  Copyright (c) 2026-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Aurena.Infrastructure.Data;

// One context's schema migration, contributed to DI so the host can run every module's migration in a
// single ordered phase before any module touches data. Each module registers its own migrator (it owns
// the context type and any pre-migration fix-up); SchemaMigrationInitializer resolves them all and runs
// them. Kept internal: modules register via AddDatabaseMigrator, they never implement this themselves.
internal interface IDatabaseMigrator
{
    Task MigrateAsync(CancellationToken cancellationToken);
}

// Migrates a single DbContext in its own scope. The optional beforeMigrate hook runs first, for the rare
// fix-up that must happen before EF reads the migrations-history table (e.g. renaming a legacy history
// table from when a module shipped under a different name).
internal sealed class DbContextMigrator<TContext>(
    IServiceScopeFactory scopeFactory,
    Func<TContext, CancellationToken, Task>? beforeMigrate) : IDatabaseMigrator
    where TContext : DbContext
{
    public async Task MigrateAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TContext>();

        if (beforeMigrate is not null)
        {
            await beforeMigrate(context, cancellationToken);
        }

        await context.Database.MigrateAsync(cancellationToken);
    }
}

public static class DatabaseMigratorServiceCollectionExtensions
{
    // Register a context's schema migration into the shared startup migration phase. Pass beforeMigrate
    // only when a fix-up must run before EF reads the migrations-history table. Register alongside the
    // context (next to AddDbContext / AddUnitOfWork).
    public static IServiceCollection AddDatabaseMigrator<TContext>(
        this IServiceCollection services,
        Func<TContext, CancellationToken, Task>? beforeMigrate = null)
        where TContext : DbContext
    {
        return services.AddSingleton<IDatabaseMigrator>(sp =>
            new DbContextMigrator<TContext>(sp.GetRequiredService<IServiceScopeFactory>(), beforeMigrate));
    }

    // Registers the startup phase that runs every module's migrator before any module's data work. The
    // host calls this once; the IDatabaseMigrator seam stays internal (modules contribute via
    // AddDatabaseMigrator, never by implementing the orchestration themselves).
    public static IServiceCollection AddSchemaMigrations(this IServiceCollection services)
    {
        return services.AddHostedService<SchemaMigrationInitializer>();
    }
}
