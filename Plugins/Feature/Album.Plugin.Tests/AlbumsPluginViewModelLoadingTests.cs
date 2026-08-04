// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using Album.Plugin.Events;

namespace Album.Plugin.Tests;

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
        harness.Bus.PublishSync(new AlbumsAddedEvent(
            ImmutableArray<Data.Models.AlbumSnapshot>.Empty, PreSorted: true, IsInitialBatch: true));

        Assert.False(harness.Vm.IsLibraryLoading);
    }
}
