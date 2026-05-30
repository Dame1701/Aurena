// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Microsoft.EntityFrameworkCore;

namespace Audora.Infrastructure.Data;

/// <summary>
///     Single seam for SQLite configuration shared by every Audora DbContext. Each plugin keeps
///     its own context, migrations and history table, but routes connection setup through here so
///     concurrency PRAGMAs are applied consistently. This is also the one place a future provider
///     swap (e.g. PostgreSQL) would touch.
/// </summary>
public static class AudoraSqliteOptions
{
    public static DbContextOptionsBuilder UseAudoraSqlite(
        this DbContextOptionsBuilder options, string migrationsHistoryTable, string? migrationsAssembly = null)
    {
        Directory.CreateDirectory(AudoraPaths.DataDirectory);

        return options
            .UseSqlite($"Data Source={AudoraPaths.DatabasePath}", sqlite =>
            {
                sqlite.MigrationsHistoryTable(migrationsHistoryTable);
                if (migrationsAssembly is not null)
                {
                    sqlite.MigrationsAssembly(migrationsAssembly);
                }
            })
            .AddInterceptors(AudoraSqliteConnectionInterceptor.Instance);
    }
}
