// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore;

namespace AudioTransformation.Plugin.Data.Repository;

/// <summary>
///     This plugin once shipped as Ripper.Plugin, so its EF migrations-history table was named
///     <see cref="LegacyTableName" />. The plugin is now AudioTransformation.Plugin and the table is
///     <see cref="TableName" />. EF reads the history table (under the configured name) before applying
///     any migration, so the rename cannot live in a migration file — it has to happen first.
///     <see cref="RenameLegacyTableAsync" /> does that once, idempotently, immediately before
///     <c>MigrateAsync</c>.
/// </summary>
internal static class EncodingProfileMigrationsHistory
{
    public const string TableName = "__AudioTransformationPluginMigrationsHistory";
    private const string LegacyTableName = "__RipperPluginMigrationsHistory";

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
