// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Windows.Input;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Playback;
using Avalonia.Threading;
using ReactiveUI;

namespace Aurena.UI.Common;

// The transport's "Up Next" panel: the live list of queued entries, a count for the button badge, and the
// clear gesture. It only reads and reflects the queue — every mutation goes through the audio lane via a
// command (remove on each item, clear here). Rebuilt wholesale from each PlayQueueChangedEvent snapshot, so
// there is no incremental list state to drift. Hidden while a take-over shell (the Jukebox) owns playback,
// where the queue is inert.
public sealed class PlayQueueViewModel : ViewModelBase
{
    private readonly IMemoryMessageBus _messageBus;

    public PlayQueueViewModel(IMemoryMessageBus messageBus, IPlayQueue playQueue, IDispatcher dispatcher)
        : base(dispatcher, messageBus)
    {
        _messageBus = messageBus;
        ClearCommand = ReactiveCommand.Create(() => messageBus.Publish(new ClearPlayQueueRequestedEvent()));

        // The queue owner announces every change on its lane; rebuild the list (marshalled to the UI thread).
        SubscribeOnUi<PlayQueueChangedEvent>(e => Rebuild(e.Entries));
        // A take-over shell (Jukebox) bypasses the queue, so hide the panel while one is active.
        SubscribeOnUi<ShellModeChangedEvent>(e => IsAvailable = e.Mode is null);

        // Seed from the current queue in case entries already exist when this singleton is first shown.
        Rebuild([.. playQueue.CurrentEntries]);
    }

    public ObservableCollection<PlayQueueItemViewModel> Entries { get; } = [];

    public int Count => Entries.Count;

    public bool HasEntries => Entries.Count > 0;

    // Whether the "Up Next" button shows at all: only in the standard player shell, not while a take-over
    // shell owns playback.
    public bool IsAvailable
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;

    public ICommand ClearCommand { get; }

    /// <summary>
    ///     Asks for a queued entry to be moved beside another. Like every other queue edit this is a command
    ///     onto the audio lane, which owns the entries — the panel never reorders its own list, it waits to
    ///     be rebuilt from the queue that results (AURBUS002).
    /// </summary>
    public void RequestMove(Guid entryId, Guid targetEntryId, bool insertBefore)
        => _messageBus.Publish(new ReorderPlayQueueRequestedEvent(entryId, targetEntryId, insertBefore));

    private void Rebuild(ImmutableArray<PlayQueueEntrySnapshot> entries)
    {
        Entries.Clear();
        foreach (var entry in entries)
        {
            Entries.Add(new PlayQueueItemViewModel(entry, _messageBus));
        }

        this.RaisePropertyChanged(nameof(Count));
        this.RaisePropertyChanged(nameof(HasEntries));
    }
}