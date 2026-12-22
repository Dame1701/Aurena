// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;

namespace Aurena.Hosts.Library;

// Keeps the live DeletionSettings singleton — the one FileRemover reads to decide whether a delete goes to the
// Trash — current when the user toggles the preference in Library settings. Owns the singleton and applies each
// change on its own bus lane; FileRemover only ever reads it. Mirrors BackupSettingsCoordinator.
internal sealed class DeletionSettingsCoordinator
{
    private readonly DeletionSettings _settings;

    public DeletionSettingsCoordinator(IMemoryMessageBus messageBus, DeletionSettings settings)
    {
        _settings = settings;
        messageBus.Subscribe<DeletionSettingsChangedEvent>(OnSettingsChanged);
    }

    private void OnSettingsChanged(DeletionSettingsChangedEvent e)
    {
        _settings.MoveDeletedFilesToTrash = e.MoveDeletedFilesToTrash;
    }
}