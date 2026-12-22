// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;

namespace Albums.Plugin.Tests;

// The open album's live reload re-reads the album from the store and then rebuilds the bound Tracks
// collection. Started as fire-and-forget it returned before doing any of that, so the bus moved straight
// on to the next event and two reloads could interleave — the slower one's rebuild landing last and
// leaving the previous album's rows under the current album's header. Awaiting it inline keeps it inside
// the bus's per-subscriber serial guard.
public class TrackListViewModelReloadSerialisationTests
{
    [Fact]
    public void OpenAlbumReload_IsAwaitedByTheBus_NotStartedAndAbandoned()
    {
        // Arrange
        using var harness = new TrackListViewModelHarness();

        // Act
        var handlers = harness.Bus.HandlersFor<MediaBrowserTrackCollectionChangedEvent>();

        // Assert
        var handler = Assert.Single(handlers);
        Assert.Equal(typeof(Task), handler.Method.ReturnType);
    }
}