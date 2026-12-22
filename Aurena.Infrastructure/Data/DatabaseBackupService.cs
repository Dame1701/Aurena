// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Globalization;
using Aurena.Core.Services;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure.Data;

// Backs up and restores the single SQLite datastore. A backup is a live snapshot (SQLite's online backup
// API streams pages while other connections read/write, WAL-safe), written into the backups directory with a
// UTC-timestamped name that doubles as the record of when it was taken. A restore is only *staged* here — the
// actual file swap happens on the next launch, before any DbContext opens (see DatabaseRestore), so caches never
// see a file changing underneath them. The paths are injected (DI supplies the AurenaPaths values) so the service
// can be exercised against a temp folder in tests. Internal: the host and UI consume IDatabaseBackupService.
internal sealed class DatabaseBackupService(
    string databasePath,
    string backupsDirectory,
    string pendingRestorePath,
    ILogger<DatabaseBackupService> logger) : IDatabaseBackupService
{
    // aurena-datastore-yyyyMMdd-HHmmss[.db] — the timestamp block is fixed-width so it parses back regardless
    // of any collision suffix, and the prefix/extension match the live database so backups are recognisable.
    private const string Prefix = "aurena-datastore-";
    private const string Extension = ".db";
    private const string TimestampFormat = "yyyyMMdd-HHmmss";

    // A table every Aurena datastore has (the core context's migrations-history table). Its presence is how a
    // restore candidate is told apart from an unrelated SQLite file the user might have pointed at by mistake.
    private const string IdentityTable = "__AurenaMigrationsHistory";

    public async Task<BackupFileInfo> CreateBackupAsync(CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(backupsDirectory);

        var createdUtc = DateTimeOffset.UtcNow;
        var path = UniquePathFor(createdUtc);

        await Task.Run(() => BackupTo(path), cancellationToken);

        var size = new FileInfo(path).Length;
        logger.LogInformation("Created database backup {Path} ({Size} bytes)", path, size);
        return new BackupFileInfo(path, createdUtc, size);
    }

    public IReadOnlyList<BackupFileInfo> ListBackups()
    {
        if (!Directory.Exists(backupsDirectory))
        {
            return [];
        }

        return Directory.EnumerateFiles(backupsDirectory, $"{Prefix}*{Extension}")
            .Select(TryDescribe)
            .OfType<BackupFileInfo>()
            .OrderByDescending(b => b.CreatedUtc)
            .ToArray();
    }

    public int PruneBackups(int keepCount)
    {
        if (keepCount <= 0)
        {
            return 0;
        }

        var deleted = 0;
        foreach (var backup in ListBackups().Skip(keepCount))
        {
            try
            {
                File.Delete(backup.Path);
                deleted++;
            }
            catch (IOException ex)
            {
                logger.LogWarning(ex, "Could not prune backup {Path}", backup.Path);
            }
            catch (UnauthorizedAccessException ex)
            {
                logger.LogWarning(ex, "Could not prune backup {Path}", backup.Path);
            }
        }

        if (deleted > 0)
        {
            logger.LogInformation("Pruned {Count} old database backup(s), keeping {Keep}", deleted, keepCount);
        }

        return deleted;
    }

    public async Task ExportBackupAsync(
        string backupPath, string destinationPath, CancellationToken cancellationToken = default)
    {
        await Task.Run(() => File.Copy(backupPath, destinationPath, true), cancellationToken);
        logger.LogInformation("Exported backup {Source} to {Destination}", backupPath, destinationPath);
    }

    public void StageRestore(string backupPath)
    {
        if (!File.Exists(backupPath))
        {
            throw new BackupRestoreException($"The backup file '{backupPath}' does not exist.");
        }

        Validate(backupPath);

        // Copy (not move) so the user's chosen source file is left intact; the swap on next launch consumes the
        // staged copy. Overwrite any earlier staged restore — the most recent choice wins.
        if (Path.GetDirectoryName(pendingRestorePath) is { Length: > 0 } directory)
        {
            Directory.CreateDirectory(directory);
        }

        File.Copy(backupPath, pendingRestorePath, true);
        logger.LogInformation("Staged restore from {Source}; will be applied on next launch", backupPath);
    }

    // Opens the candidate read-only and confirms SQLite can read it, that it passes a quick integrity check,
    // and that it carries the Aurena identity table — so a corrupt file or an unrelated .db is rejected here,
    // before it can be swapped in and break the next launch.
    private static void Validate(string backupPath)
    {
        try
        {
            using var connection = new SqliteConnection(
                new SqliteConnectionStringBuilder
                    {
                        DataSource = backupPath,
                        Mode = SqliteOpenMode.ReadOnly,
                        Pooling = false
                    }
                    .ToString());
            connection.Open();

            using var check = connection.CreateCommand();
            check.CommandText = "PRAGMA quick_check;";
            if (check.ExecuteScalar() as string != "ok")
            {
                throw new BackupRestoreException(
                    "The backup file failed its integrity check and cannot be restored.");
            }

            using var identity = connection.CreateCommand();
            identity.CommandText =
                "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = $name;";
            identity.Parameters.AddWithValue("$name", IdentityTable);
            if (Convert.ToInt64(identity.ExecuteScalar(), CultureInfo.InvariantCulture) == 0)
            {
                throw new BackupRestoreException(
                    "The chosen file is not an Aurena database backup.");
            }
        }
        catch (SqliteException ex)
        {
            throw new BackupRestoreException($"The backup file could not be opened as a database: {ex.Message}");
        }
    }

    private void BackupTo(string destinationPath)
    {
        using var source = new SqliteConnection(
            new SqliteConnectionStringBuilder
            {
                DataSource = databasePath,
                Pooling = false
            }.ToString());
        using var destination = new SqliteConnection(
            new SqliteConnectionStringBuilder
            {
                DataSource = destinationPath,
                Pooling = false
            }.ToString());
        source.Open();
        destination.Open();

        // Unpooled so disposing releases the file at once: a pooled connection keeps its handle open, and
        // Windows then refuses to delete the backup when it is pruned.
        //
        // Online backup: copies committed pages into a fresh single file (no -wal/-shm sidecars), consistent
        // even while the app keeps writing through its own connections.
        source.BackupDatabase(destination);
    }

    // Timestamp to the second; on the rare same-second collision (e.g. two manual backups) append a counter so
    // neither snapshot is lost. The fixed-width timestamp block still parses back — TryDescribe ignores any suffix.
    private string UniquePathFor(DateTimeOffset createdUtc)
    {
        var stamp = createdUtc.UtcDateTime.ToString(TimestampFormat, CultureInfo.InvariantCulture);
        var path = Path.Combine(backupsDirectory, $"{Prefix}{stamp}{Extension}");
        var counter = 1;
        while (File.Exists(path))
        {
            path = Path.Combine(backupsDirectory, $"{Prefix}{stamp}-{counter++}{Extension}");
        }

        return path;
    }

    private static BackupFileInfo? TryDescribe(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        if (!name.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var stamp = name[Prefix.Length..];
        if (stamp.Length < TimestampFormat.Length
            || !DateTimeOffset.TryParseExact(
                stamp[..TimestampFormat.Length], TimestampFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var createdUtc))
        {
            return null;
        }

        return new BackupFileInfo(path, createdUtc, new FileInfo(path).Length);
    }
}