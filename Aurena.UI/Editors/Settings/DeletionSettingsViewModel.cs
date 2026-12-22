// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Avalonia.Threading;
using ReactiveUI;

namespace Aurena.UI.Editors;

// Drives the "Deleting files" row under Library: a single toggle for whether deleting an album's files or a
// podcast's downloads moves them to the OS Trash / Recycle Bin (recoverable) or erases them permanently.
// Auto-saves like the other settings sections — the toggle persists on change via DeletionSettingsChangedEvent,
// which DeletionSettingsCoordinator applies to the live singleton FileRemover reads.
internal sealed class DeletionSettingsViewModel : ViewModelBase
{
    private readonly bool _loaded;
    private readonly IMemoryMessageBus _messageBus;

    public DeletionSettingsViewModel() : this(new DeletionSettings(), DesignStubs.MessageBus, Dispatcher.UIThread)
    {
    }

    public DeletionSettingsViewModel(DeletionSettings settings, IMemoryMessageBus messageBus, IDispatcher dispatcher)
        : base(dispatcher)
    {
        _messageBus = messageBus;

        MoveDeletedFilesToTrash = settings.MoveDeletedFilesToTrash;
        _loaded = true;
    }

    public bool MoveDeletedFilesToTrash
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            Persist();
        }
    }

    private void Persist()
    {
        // Nothing to save while the constructor is still seeding the stored value.
        if (!_loaded)
        {
            return;
        }

        _messageBus.Publish(new DeletionSettingsChangedEvent(MoveDeletedFilesToTrash));
    }
}