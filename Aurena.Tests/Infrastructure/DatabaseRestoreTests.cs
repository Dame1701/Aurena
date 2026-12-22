// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Infrastructure.Data;

namespace Aurena.Tests.Infrastructure;

public sealed class DatabaseRestoreTests : IDisposable
{
    private readonly string _databasePath;
    private readonly string _pendingPath;
    private readonly string _root;

    public DatabaseRestoreTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"aurena-restore-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
        _databasePath = Path.Combine(_root, "aurena-datastore.db");
        _pendingPath = Path.Combine(_root, "aurena-datastore.pending-restore.db");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void Apply_swaps_the_staged_file_over_the_database_and_clears_the_sidecars()
    {
        File.WriteAllText(_databasePath, "old");
        File.WriteAllText(_databasePath + "-wal", "stale-wal");
        File.WriteAllText(_databasePath + "-shm", "stale-shm");
        File.WriteAllText(_pendingPath, "new");

        var applied = DatabaseRestore.Apply(_pendingPath, _databasePath);

        Assert.True(applied);
        Assert.Equal("new", File.ReadAllText(_databasePath));
        Assert.False(File.Exists(_pendingPath));
        // A restored single-file database has no WAL; a leftover sidecar from the old database would corrupt it.
        Assert.False(File.Exists(_databasePath + "-wal"));
        Assert.False(File.Exists(_databasePath + "-shm"));
        // The rollback copy is cleaned up on success.
        Assert.False(File.Exists(_databasePath + ".pre-restore"));
    }

    [Fact]
    public void Apply_is_a_no_op_when_nothing_is_staged()
    {
        File.WriteAllText(_databasePath, "current");

        var applied = DatabaseRestore.Apply(_pendingPath, _databasePath);

        Assert.False(applied);
        Assert.Equal("current", File.ReadAllText(_databasePath));
    }

    [Fact]
    public void Apply_creates_the_database_when_none_exists_yet()
    {
        File.WriteAllText(_pendingPath, "fresh");

        var applied = DatabaseRestore.Apply(_pendingPath, _databasePath);

        Assert.True(applied);
        Assert.Equal("fresh", File.ReadAllText(_databasePath));
        Assert.False(File.Exists(_pendingPath));
    }
}