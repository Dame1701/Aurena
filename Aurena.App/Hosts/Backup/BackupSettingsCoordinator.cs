// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;

namespace Aurena.Hosts.Backup;

// Keeps the live BackupSettings singleton — the one AutomaticBackupService reads to decide when a snapshot is
// due — current when the user edits the Backups panel. Owns the singleton and applies each change on its own
// bus lane; the scheduler only ever reads it. Mirrors MediaScanSettingsCoordinator.
internal sealed class BackupSettingsCoordinator
{
    private readonly BackupSettings _settings;

    public BackupSettingsCoordinator(IMemoryMessageBus messageBus, BackupSettings settings)
    {
        _settings = settings;
        messageBus.Subscribe<BackupSettingsChangedEvent>(OnSettingsChanged);
    }

    private void OnSettingsChanged(BackupSettingsChangedEvent e)
    {
        _settings.AutomaticBackupsEnabled = e.AutomaticBackupsEnabled;
        _settings.FrequencyDays = e.FrequencyDays;
        _settings.RetentionCount = e.RetentionCount;
    }
}