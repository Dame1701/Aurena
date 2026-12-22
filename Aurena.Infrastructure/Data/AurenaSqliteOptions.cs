// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Microsoft.EntityFrameworkCore;

namespace Aurena.Infrastructure.Data;

/// <summary>
///     Single seam for SQLite configuration shared by every Aurena DbContext. Each plugin keeps
///     its own context, migrations and history table, but routes connection setup through here so
///     concurrency PRAGMAs are applied consistently. This is also the one place a future provider
///     swap (e.g. PostgreSQL) would touch.
/// </summary>
public static class AurenaSqliteOptions
{
    public static DbContextOptionsBuilder UseAurenaSqlite(
        this DbContextOptionsBuilder options, string migrationsHistoryTable, string? migrationsAssembly = null)
    {
        Directory.CreateDirectory(AurenaPaths.DataDirectory);

        return options
            .UseSqlite($"Data Source={AurenaPaths.DatabasePath}", sqlite =>
            {
                sqlite.MigrationsHistoryTable(migrationsHistoryTable);
                if (migrationsAssembly is not null)
                {
                    sqlite.MigrationsAssembly(migrationsAssembly);
                }
            })
            .AddInterceptors(AurenaSqliteConnectionInterceptor.Instance);
    }
}