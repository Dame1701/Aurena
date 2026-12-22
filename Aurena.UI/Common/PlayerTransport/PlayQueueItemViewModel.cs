// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Windows.Input;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Playback;
using ReactiveUI;

namespace Aurena.UI.Common;

// One row in the "Up Next" panel: an immutable queue-entry snapshot plus a remove gesture. Removing publishes
// the command (keyed by the entry's stable id) rather than touching the queue, so it applies on the audio
// lane like every other queue edit. Display-only otherwise — the list is rebuilt from snapshots on each change.
public sealed class PlayQueueItemViewModel : ReactiveObject
{
    public PlayQueueItemViewModel(PlayQueueEntrySnapshot entry, IMemoryMessageBus messageBus)
    {
        EntryId = entry.EntryId;
        TrackName = entry.TrackName;
        CollectionName = entry.CollectionName;
        Duration = entry.Duration;
        RemoveCommand = ReactiveCommand.Create(
            () => messageBus.Publish(new RemoveFromPlayQueueRequestedEvent(EntryId)));
    }

    public Guid EntryId { get; }

    public string TrackName { get; }

    public string CollectionName { get; }

    public TimeSpan Duration { get; }

    public ICommand RemoveCommand { get; }
}