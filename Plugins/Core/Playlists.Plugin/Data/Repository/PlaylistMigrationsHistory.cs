// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore;

namespace Playlists.Plugin.Data.Repository;

/// <summary>
///     Playlists once shipped as a plugin, so its EF migrations-history table was named
///     <see cref="LegacyTableName" />. The table is now <see cref="TableName" />. EF reads the
///     history table (under the configured name) before applying any migration, so the rename
///     cannot live in a migration file — it has to happen first. <see cref="RenameLegacyTableAsync" />
///     does that once, idempotently, immediately before <c>MigrateAsync</c>.
/// </summary>
internal static class PlaylistMigrationsHistory
{
    public const string TableName = "__PlaylistMigrationsHistory";
    private const string LegacyTableName = "__PlaylistPluginMigrationsHistory";

    public static async Task RenameLegacyTableAsync(DbContext context, CancellationToken cancellationToken)
    {
        var present = await context.Database
            .SqlQuery<string>(
                $"SELECT name AS Value FROM sqlite_master WHERE type = 'table' AND name IN ({LegacyTableName}, {TableName})")
            .ToListAsync(cancellationToken);

        if (present.Contains(LegacyTableName) && !present.Contains(TableName))
        {
            await context.Database.ExecuteSqlRawAsync(
                $"ALTER TABLE \"{LegacyTableName}\" RENAME TO \"{TableName}\"", cancellationToken);
        }
    }
}