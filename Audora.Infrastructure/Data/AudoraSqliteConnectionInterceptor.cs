// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Audora.Infrastructure.Data;

/// <summary>
///     Applies the connection-level PRAGMAs that let several DbContexts share one SQLite file
///     safely. WAL lets readers run without blocking the single writer; busy_timeout makes a
///     contended writer wait instead of immediately throwing SQLITE_BUSY ("database is locked").
///     These are SQLite-only concerns and have no effect on the entity model or migrations.
/// </summary>
internal sealed class AudoraSqliteConnectionInterceptor : DbConnectionInterceptor
{
    public static readonly AudoraSqliteConnectionInterceptor Instance = new();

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
        using var command = connection.CreateCommand();
        command.CommandText =
            "PRAGMA journal_mode=WAL;" +
            "PRAGMA busy_timeout=5000;" +
            "PRAGMA synchronous=NORMAL;";
        command.ExecuteNonQuery();
    }
}
