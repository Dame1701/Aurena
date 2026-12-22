// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Albums.Plugin.Data.Models;
using Albums.Plugin.Events;

namespace Albums.Plugin.Tests;

// The loading gate that keeps the shared empty-state page ("No albums found — scan your pools") from
// flashing over the grid while the async library load is still in flight after the tab is shown. IsLoading
// starts true and only drops once the initial batch of albums has arrived.
public sealed class AlbumsPluginViewModelLoadingTests
{
    [Fact]
    public void IsLoading_TrueUntilInitialBatchArrives()
    {
        using var harness = new AlbumsPluginViewModelHarness();

        // Before any load result, the tab is loading — the empty-state page must stay collapsed.
        Assert.True(harness.Vm.IsLibraryLoading);

        // The first batch (even an empty one) is the load settling.
        harness.Bus.PublishSync(new AlbumGridBatchLoadedEvent(
            ImmutableArray<AlbumSnapshot>.Empty, true, true));

        Assert.False(harness.Vm.IsLibraryLoading);
    }
}