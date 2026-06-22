using Aurena.Core.TypedIds;
using Aurena.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Events;
using RetroFormats.Plugin.Search;

namespace RetroFormats.Plugin.Tests;

// RetroSearchResultsViewModel reacts to the two retro results events and marshals its result
// collections onto the UI thread via the injected IDispatcher. With an ImmediateDispatcher the updates
// run inline, so publishing an event on the bus populates/clears the collections synchronously.
public sealed class RetroSearchResultsViewModelTests
{
    private readonly SyncBus _bus = new();

    private RetroSearchResultsViewModel CreateViewModel()
    {
        // The loader is only exercised on a result click; these tests assert population/clear, which
        // never touches it (RetroCollectionLoader is internal sealed, so it can't be substituted).
        return new RetroSearchResultsViewModel(
            _bus, null!, new ImmediateDispatcher(), NullLogger<RetroSearchResultsViewModel>.Instance);
    }

    private static RetroCollectionSummary Summary(string name)
    {
        return new RetroCollectionSummary(
            RetroCollectionId.Generate(), name, null, null, null, null, 3);
    }

    private static RetroTrackSearchResult TrackResult(RetroCollectionSummary collection, string trackName)
    {
        var track = new RetroTrack($"{trackName}.sid") { Name = trackName };
        return new RetroTrackSearchResult(track, collection);
    }

    [Fact]
    public void CollectionResultsEvent_PopulatesCollections()
    {
        var vm = CreateViewModel();

        _bus.Publish(new RetroCollectionSearchResultsEvent([Summary("Hubbard"), Summary("Galway")]));

        Assert.Equal(2, vm.CollectionResults.Count);
        Assert.True(vm.HasCollectionResults);
        Assert.False(vm.HasNoResults);
    }

    [Fact]
    public void TrackResultsEvent_PopulatesTracks()
    {
        var vm = CreateViewModel();
        var collection = Summary("Hubbard");

        _bus.Publish(new RetroTrackSearchResultsEvent(
            [TrackResult(collection, "Commando"), TrackResult(collection, "Monty")]));

        Assert.Equal(2, vm.TrackResults.Count);
        Assert.True(vm.HasTrackResults);
    }

    [Fact]
    public void EmptyResults_ReportsHasNoResults()
    {
        var vm = CreateViewModel();

        _bus.Publish(new RetroCollectionSearchResultsEvent([]));
        _bus.Publish(new RetroTrackSearchResultsEvent([]));

        Assert.True(vm.HasNoResults);
    }

    [Fact]
    public void Clear_EmptiesBothResultSets()
    {
        var vm = CreateViewModel();
        var collection = Summary("Hubbard");
        _bus.Publish(new RetroCollectionSearchResultsEvent([collection]));
        _bus.Publish(new RetroTrackSearchResultsEvent([TrackResult(collection, "Commando")]));

        vm.Clear();

        Assert.Empty(vm.CollectionResults);
        Assert.Empty(vm.TrackResults);
        Assert.True(vm.HasNoResults);
    }

    [Fact]
    public void NewResults_ReplacePrevious()
    {
        var vm = CreateViewModel();
        _bus.Publish(new RetroCollectionSearchResultsEvent([Summary("First")]));

        _bus.Publish(new RetroCollectionSearchResultsEvent([Summary("Second"), Summary("Third")]));

        Assert.Equal(2, vm.CollectionResults.Count);
    }
}
