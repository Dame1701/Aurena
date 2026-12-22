// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Configuration;

// User controls for automatic database backups. The scheduler (AutomaticBackupService) reads the live
// singleton to decide when the next snapshot is due; there is deliberately no "last backup" timestamp
// here — the newest file in AurenaPaths.BackupsDirectory is the record, so nothing has to be written back
// after a backup runs. Persisted through SettingsPersistenceService and broadcast as BackupSettingsChangedEvent.
public class BackupSettings
{
    public const string SectionName = "Backup";

    /// <summary>When true, the scheduler creates a snapshot every <see cref="FrequencyDays" /> days.</summary>
    public bool AutomaticBackupsEnabled { get; set; }

    /// <summary>How many days between automatic snapshots. Clamped to at least one day by the scheduler.</summary>
    public int FrequencyDays { get; set; } = 1;

    /// <summary>
    ///     How many snapshots to keep — after each backup the oldest are pruned down to this count.
    ///     Zero means "keep every backup" (no automatic pruning).
    /// </summary>
    public int RetentionCount { get; set; } = 10;
}