// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Services;

/// <summary>
///     One snapshot on disk in the backups folder: its full path, the moment it was taken (from the file
///     name, so it is stable regardless of later file-system copies) and its size in bytes.
/// </summary>
public sealed record BackupFileInfo(string Path, DateTimeOffset CreatedUtc, long SizeBytes);

/// <summary>
///     Creates and manages point-in-time copies of the single SQLite datastore. Backups run against the
///     live database (SQLite's online backup API), so nothing is quiesced or detached. A restore is staged
///     here and only applied on the next launch, before any DbContext opens — see <c>DatabaseRestore</c>.
/// </summary>
public interface IDatabaseBackupService
{
    /// <summary>
    ///     Takes a snapshot of the live database into the backups folder, named with a UTC timestamp, and
    ///     returns it. Safe to call while the app is running.
    /// </summary>
    Task<BackupFileInfo> CreateBackupAsync(CancellationToken cancellationToken = default);

    /// <summary>Every snapshot currently in the backups folder, newest first.</summary>
    IReadOnlyList<BackupFileInfo> ListBackups();

    /// <summary>
    ///     Deletes the oldest snapshots until at most <paramref name="keepCount" /> remain. A count of zero
    ///     keeps everything. Returns how many were deleted.
    /// </summary>
    int PruneBackups(int keepCount);

    /// <summary>Copies an existing backup out to a caller-chosen file path (the "export" action).</summary>
    Task ExportBackupAsync(string backupPath, string destinationPath, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Validates <paramref name="backupPath" /> (a readable, integrity-checked SQLite file that looks
    ///     like an Aurena datastore) and stages it for restore on the next launch. Throws
    ///     <see cref="BackupRestoreException" /> when the file is unusable, so the caller can surface a clear
    ///     message instead of restarting into a broken database. Any schema older than this build is migrated
    ///     forward on the next launch by the normal startup migration phase.
    /// </summary>
    void StageRestore(string backupPath);
}

/// <summary>Thrown when a chosen restore file is missing, not a valid SQLite database, or not an Aurena datastore.</summary>
public sealed class BackupRestoreException(string message) : Exception(message);