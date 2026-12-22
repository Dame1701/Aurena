// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

// Broadcast when the user toggles "move deleted files to the Trash" in Library settings. Concrete cross-assembly
// subscribers — the host's DeletionSettingsCoordinator (updates the live singleton FileRemover reads) and
// SettingsPersistenceService (saves it) — so it is an integration event, a notification carrying the new value.
public sealed record DeletionSettingsChangedEvent(bool MoveDeletedFilesToTrash) : AppEvent, IIntegrationEvent;