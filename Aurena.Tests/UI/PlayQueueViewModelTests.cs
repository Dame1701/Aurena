// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.Events;
using Aurena.Core.Playback;
using Aurena.Core.Shell;
using Aurena.UI.Common;

namespace Aurena.Tests.UI;

// Pins the "Up Next" panel view-model: it mirrors the queue from PlayQueueChangedEvent snapshots, seeds from
// the live queue on construction, hides while a take-over shell owns playback, and routes every edit through a
// command rather than touching the queue.
public sealed class PlayQueueViewModelTests
{
    private readonly SyncBus _bus = new();
    private readonly StubPlayQueue _queue = new();

    private PlayQueueViewModel CreateViewModel() => new(_bus, _queue, new ImmediateDispatcher());

    private static PlayQueueEntrySnapshot Entry(string name)
        => new(Guid.NewGuid(), name, "Album", TimeSpan.FromMinutes(3));

    [Fact]
    public void SeedsFromCurrentEntriesOnConstruction()
    {
        // Arrange — the queue already has entries when the panel is first built.
        _queue.Entries = [Entry("A"), Entry("B")];

        // Act
        var vm = CreateViewModel();

        // Assert
        Assert.Equal(2, vm.Count);
        Assert.True(vm.HasEntries);
        Assert.Equal("A", vm.Entries[0].TrackName);
    }

    [Fact]
    public void RebuildsFromPlayQueueChangedEvent()
    {
        // Arrange
        var vm = CreateViewModel();
        Assert.False(vm.HasEntries);

        // Act
        _bus.Publish(new PlayQueueChangedEvent([Entry("X"), Entry("Y"), Entry("Z")]));

        // Assert
        Assert.Equal(3, vm.Count);
        Assert.Collection(vm.Entries,
            e => Assert.Equal("X", e.TrackName),
            e => Assert.Equal("Y", e.TrackName),
            e => Assert.Equal("Z", e.TrackName));
    }

    [Fact]
    public void HiddenWhileTakeOverShellActive_VisibleInStandardShell()
    {
        // Arrange
        var vm = CreateViewModel();
        Assert.True(vm.IsAvailable);

        // Act — a plugin's shell mode takes over.
        _bus.Publish(new ShellModeChangedEvent(new TestShellMode()));
        Assert.False(vm.IsAvailable);

        // Back to the standard player shell (null).
        _bus.Publish(new ShellModeChangedEvent(null));
        Assert.True(vm.IsAvailable);
    }

    [Fact]
    public void ClearCommand_PublishesClearRequest()
    {
        // Arrange
        var vm = CreateViewModel();

        // Act
        vm.ClearCommand.Execute(null);

        // Assert
        Assert.Single(_bus.Published.OfType<ClearPlayQueueRequestedEvent>());
    }

    [Fact]
    public void ItemRemoveCommand_PublishesRemoveRequestForThatEntry()
    {
        // Arrange
        var entry = Entry("A");
        var vm = CreateViewModel();
        _bus.Publish(new PlayQueueChangedEvent([entry]));

        // Act
        vm.Entries[0].RemoveCommand.Execute(null);

        // Assert — the command targets the entry's stable id.
        var request = Assert.Single(_bus.Published.OfType<RemoveFromPlayQueueRequestedEvent>());
        Assert.Equal(entry.EntryId, request.EntryId);
    }

    private sealed class StubPlayQueue : IPlayQueue
    {
        public ImmutableArray<PlayQueueEntrySnapshot> Entries { get; set; } = [];

        public bool HasEntries => Entries.Length > 0;

        public IReadOnlyList<PlayQueueEntrySnapshot> CurrentEntries => Entries;
    }

    private sealed record TestShellMode : ShellMode
    {
        public override string Id => "test";
    }
}