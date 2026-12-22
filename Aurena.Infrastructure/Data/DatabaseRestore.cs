// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace Aurena.Infrastructure.Data;

/// <summary>
///     Applies a restore that <see cref="DatabaseBackupService.StageRestore" /> staged on a previous run. The
///     host calls <see cref="ApplyPendingRestore" /> at the very start of launch — before any DbContext opens
///     or any cache hydrates — so the whole "detach the live database, swap it, re-attach" problem disappears:
///     the file is swapped while nothing holds it, and normal startup then loads every cache from the restored
///     database. No-op when nothing is staged.
/// </summary>
public static class DatabaseRestore
{
    /// <summary>
    ///     If a restore is staged at <see cref="AurenaPaths.PendingRestorePath" />, swaps it over the live
    ///     database and returns true. Returns false when nothing is staged. Throws only if the swap fails after
    ///     the original database has been preserved as a rollback — so the caller can log and continue against
    ///     the original.
    /// </summary>
    public static bool ApplyPendingRestore()
        => Apply(AurenaPaths.PendingRestorePath, AurenaPaths.DatabasePath);

    // Path-injectable core so it can be exercised against temp files in tests. The old database is moved aside
    // to a rollback copy first; the stale -wal/-shm sidecars are then removed (a restored single-file database
    // has none, and a leftover WAL from the old database would corrupt it); finally the staged file takes the
    // database's place. If that final move fails, the rollback copy is put back so launch continues on the
    // original database rather than none at all.
    internal static bool Apply(string pendingPath, string databasePath)
    {
        if (!File.Exists(pendingPath))
        {
            return false;
        }

        var rollbackPath = databasePath + ".pre-restore";
        TryDelete(rollbackPath);

        if (File.Exists(databasePath))
        {
            File.Move(databasePath, rollbackPath);
        }

        TryDelete(databasePath + "-wal");
        TryDelete(databasePath + "-shm");

        try
        {
            File.Move(pendingPath, databasePath);
        }
        catch
        {
            // The swap failed with the database already moved aside — put it back so the app still has a
            // database to open. The staged file is left in place so the restore is retried on the next launch.
            if (File.Exists(rollbackPath) && !File.Exists(databasePath))
            {
                File.Move(rollbackPath, databasePath);
            }

            throw;
        }

        TryDelete(rollbackPath);
        return true;
    }

    private static void TryDelete(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}