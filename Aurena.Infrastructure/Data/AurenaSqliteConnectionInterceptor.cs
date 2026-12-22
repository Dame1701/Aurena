// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Aurena.Infrastructure.Data;

/// <summary>
///     Applies the connection-level PRAGMAs that let several DbContexts share one SQLite file
///     safely. WAL lets readers run without blocking the single writer; busy_timeout makes a
///     contended writer wait instead of immediately throwing SQLITE_BUSY ("database is locked").
///     These are SQLite-only concerns and have no effect on the entity model or migrations.
/// </summary>
internal sealed class AurenaSqliteConnectionInterceptor : DbConnectionInterceptor
{
    public static readonly AurenaSqliteConnectionInterceptor Instance = new();

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        ApplyPragmas(connection);
    }

    public override Task ConnectionOpenedAsync(
        DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        ApplyPragmas(connection);
        return Task.CompletedTask;
    }

    private static void ApplyPragmas(DbConnection connection)
    {
        // SQLite's built-in lower() folds ASCII only, so "Édith" never matched "édith" in a LINQ ToLower() filter.
        // Replace it with the same invariant folding the C# side uses.
        if (connection is SqliteConnection sqlite)
        {
            sqlite.CreateFunction("lower", (string? text) => text?.ToLowerInvariant(), isDeterministic: true);
        }

        using var command = connection.CreateCommand();
        command.CommandText =
            "PRAGMA journal_mode=WAL;" +
            "PRAGMA busy_timeout=5000;" +
            "PRAGMA synchronous=NORMAL;";
        command.ExecuteNonQuery();
    }
}