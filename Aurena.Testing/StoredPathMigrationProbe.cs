// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Data.Sqlite;

namespace Aurena.Testing;

/// <summary>
///     Drives a context's migrations up to the one before the path clean-up, seeds a row the way a Windows
///     install wrote it ('\' separators) and an absolute path that must survive, then applies the rest and
///     reports what the column holds. Seeding is generic: every required column gets a placeholder.
/// </summary>
public static class StoredPathMigrationProbe
{
    public const string LegacyRelative = @"Artist\Album\01.flac";
    public const string Absolute = @"C:\Outside\the\pool.flac";

    public static async Task<(string Relative, string Absolute)> MigrateAsync<TContext>(
        Func<string, TContext> createContext, string previousMigration, string table, string column)
        where TContext : DbContext
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"aurena-pathmig-{Guid.NewGuid():N}.db");
        AppContext.SetSwitch(StoredPathSeparators.ForceSwitch, true);
        try
        {
            await using var context = createContext(dbPath);
            var migrator = context.GetService<IMigrator>();
            await migrator.MigrateAsync(previousMigration);

            await context.Database.OpenConnectionAsync();
            var connection = context.Database.GetDbConnection();
            await using (var pragma = connection.CreateCommand())
            {
                // Placeholder rows have no parents; the clean-up under test never touches relationships.
                pragma.CommandText = "PRAGMA foreign_keys = OFF;";
                await pragma.ExecuteNonQueryAsync();
            }

            var relativeId = await InsertAsync(connection, table, column, LegacyRelative);
            var absoluteId = await InsertAsync(connection, table, column, Absolute);

            await migrator.MigrateAsync();

            return (await ReadAsync(connection, table, column, relativeId),
                await ReadAsync(connection, table, column, absoluteId));
        }
        finally
        {
            AppContext.SetSwitch(StoredPathSeparators.ForceSwitch, false);
            SqliteConnection.ClearAllPools();
            File.Delete(dbPath);
        }
    }

    private static async Task<string> InsertAsync(
        System.Data.Common.DbConnection connection, string table, string column, string value)
    {
        var rowKey = Guid.NewGuid().ToString();
        var names = new List<string>();
        var values = new List<string>();

        await using (var info = connection.CreateCommand())
        {
            info.CommandText = $"PRAGMA table_info(\"{table}\");";
            await using var reader = await info.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var name = reader.GetString(1);
                var type = reader.GetString(2).ToUpperInvariant();
                var required = reader.GetInt32(3) == 1 || reader.GetInt32(5) > 0;
                if (!required && name != column)
                {
                    continue;
                }

                names.Add($"\"{name}\"");
                values.Add(name == column ? Quote(value)
                    : type == "INTEGER" ? "0"
                    : type == "BLOB" ? "zeroblob(16)"
                    : Quote(rowKey));
            }
        }

        await using var insert = connection.CreateCommand();
        insert.CommandText =
            $"INSERT INTO \"{table}\" ({string.Join(",", names)}) VALUES ({string.Join(",", values)});";
        await insert.ExecuteNonQueryAsync();
        return value;
    }

    private static async Task<string> ReadAsync(
        System.Data.Common.DbConnection connection, string table, string column, string originalValue)
    {
        // The row is found by its seeded value, or by its normalised form when the migration rewrote it.
        await using var select = connection.CreateCommand();
        select.CommandText =
            $"SELECT \"{column}\" FROM \"{table}\" WHERE \"{column}\" IN ($original, replace($original, '\\', '/'));";
        var parameter = select.CreateParameter();
        parameter.ParameterName = "$original";
        parameter.Value = originalValue;
        select.Parameters.Add(parameter);
        return (string)(await select.ExecuteScalarAsync())!;
    }

    private static string Quote(string value) => $"'{value.Replace("'", "''")}'";
}
