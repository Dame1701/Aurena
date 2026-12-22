// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Services;
using Aurena.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.Infrastructure;

public sealed class DatabaseBackupServiceTests : IDisposable
{
    private readonly string _backupsDirectory;
    private readonly string _databasePath;
    private readonly string _pendingRestorePath;
    private readonly string _root;

    public DatabaseBackupServiceTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"aurena-backup-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
        _databasePath = Path.Combine(_root, "aurena-datastore.db");
        _backupsDirectory = Path.Combine(_root, "backups");
        _pendingRestorePath = Path.Combine(_root, "aurena-datastore.pending-restore.db");
    }

    public void Dispose()
    {
        // Release any pooled SQLite connections holding the temp files open before removing them.
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public async Task CreateBackupAsync_writes_a_readable_copy_of_the_data()
    {
        CreateAurenaDatabase(_databasePath, "hello");
        var service = NewService();

        var backup = await service.CreateBackupAsync();

        Assert.True(File.Exists(backup.Path));
        Assert.Equal("hello", ReadProbe(backup.Path));
        Assert.Single(service.ListBackups());
    }

    [Fact]
    public async Task PruneBackups_keeps_only_the_requested_number()
    {
        CreateAurenaDatabase(_databasePath, "data");
        var service = NewService();
        for (var i = 0; i < 5; i++)
        {
            await service.CreateBackupAsync();
        }

        var deleted = service.PruneBackups(2);

        Assert.Equal(3, deleted);
        Assert.Equal(2, service.ListBackups().Count);
    }

    [Fact]
    public void PruneBackups_with_zero_keeps_everything()
    {
        var service = NewService();
        var backup1 = MakeBackupFile("20260101-000000");
        var backup2 = MakeBackupFile("20260102-000000");

        Assert.Equal(0, service.PruneBackups(0));
        Assert.True(File.Exists(backup1));
        Assert.True(File.Exists(backup2));
    }

    [Fact]
    public void StageRestore_copies_a_valid_backup_to_the_pending_path()
    {
        CreateAurenaDatabase(_databasePath, "restore-me");
        var backupPath = Path.Combine(_root, "chosen.db");
        File.Copy(_databasePath, backupPath);
        var service = NewService();

        service.StageRestore(backupPath);

        Assert.True(File.Exists(_pendingRestorePath));
        Assert.Equal("restore-me", ReadProbe(_pendingRestorePath));
    }

    [Fact]
    public void StageRestore_rejects_a_file_that_is_not_a_database()
    {
        var garbage = Path.Combine(_root, "notadb.db");
        File.WriteAllText(garbage, "this is not a sqlite file");
        var service = NewService();

        Assert.Throws<BackupRestoreException>(() => service.StageRestore(garbage));
        Assert.False(File.Exists(_pendingRestorePath));
    }

    [Fact]
    public void StageRestore_rejects_a_database_that_is_not_an_Aurena_datastore()
    {
        var foreign = Path.Combine(_root, "other.db");
        using (var connection = new SqliteConnection(
                   new SqliteConnectionStringBuilder
                   {
                       DataSource = foreign
                   }.ToString()))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE Unrelated (Id INTEGER);";
            command.ExecuteNonQuery();
        }

        var service = NewService();

        Assert.Throws<BackupRestoreException>(() => service.StageRestore(foreign));
        Assert.False(File.Exists(_pendingRestorePath));
    }

    private DatabaseBackupService NewService()
        => new(_databasePath, _backupsDirectory, _pendingRestorePath,
            NullLogger<DatabaseBackupService>.Instance);

    private string MakeBackupFile(string timestampBlock)
    {
        Directory.CreateDirectory(_backupsDirectory);
        var path = Path.Combine(_backupsDirectory, $"aurena-datastore-{timestampBlock}.db");
        File.WriteAllText(path, "x");
        return path;
    }

    // Builds a minimal database carrying the identity table the service checks for, plus a Probe table so a
    // backup/restore can be verified to have carried the data across.
    private static void CreateAurenaDatabase(string path, string probeValue)
    {
        using var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder
            {
                DataSource = path
            }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            "CREATE TABLE __AurenaMigrationsHistory (MigrationId TEXT PRIMARY KEY, ProductVersion TEXT);" +
            "CREATE TABLE Probe (Value TEXT);" +
            "INSERT INTO Probe (Value) VALUES ($value);";
        command.Parameters.AddWithValue("$value", probeValue);
        command.ExecuteNonQuery();
    }

    private static string? ReadProbe(string path)
    {
        using var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder
            {
                DataSource = path,
                Mode = SqliteOpenMode.ReadOnly
            }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Value FROM Probe LIMIT 1;";
        return command.ExecuteScalar() as string;
    }
}