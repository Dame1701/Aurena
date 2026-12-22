// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

// Broadcast when the user edits the Backups panel. Concrete cross-assembly subscribers — the host's
// BackupSettingsCoordinator (updates the live singleton the scheduler reads) and SettingsPersistenceService
// (saves it) — so it is an integration event, a notification carrying the three chosen values.
public sealed record BackupSettingsChangedEvent(
    bool AutomaticBackupsEnabled,
    int FrequencyDays,
    int RetentionCount) : AppEvent, IIntegrationEvent;