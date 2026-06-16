// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.UI;
using Aurena.UI.Threading;
using Avalonia.Threading;
using DynamicData;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using RetroFormats.Plugin.Library;

namespace RetroFormats.Plugin.Search;

// The host renders this in its search-results area while the Retro tab is active. Subscribes to the
// two retro results events, exposes collection + subsong result lists, and opens the chosen result via
// the shared on-demand hydrate path (subsong results open focused on that subsong).
internal sealed class RetroSearchResultsViewModel : ReactiveObject, ISearchResultsViewModel
{
    private readonly RetroCollectionLoader _collectionLoader;
    private readonly IDispatcher _dispatcher;
    private readonly ILogger<RetroSearchResultsViewModel> _logger;
    private readonly IMemoryMessageBus _messageBus;

    public RetroSearchResultsViewModel(
        IMemoryMessageBus messageBus,
        RetroCollectionLoader collectionLoader,
        IDispatcher dispatcher,
        ILogger<RetroSearchResultsViewModel> logger)
    {
        _messageBus = messageBus;
        _collectionLoader = collectionLoader;
        _dispatcher = dispatcher;
        _logger = logger;

        CollectionResults.CollectionChanged += (_, _) =>
        {
            this.RaisePropertyChanged(nameof(HasCollectionResults));
            this.RaisePropertyChanged(nameof(HasNoResults));
        };
        TrackResults.CollectionChanged += (_, _) =>
        {
            this.RaisePropertyChanged(nameof(HasTrackResults));
            this.RaisePropertyChanged(nameof(HasNoResults));
        };

        messageBus.Subscribe<RetroCollectionSearchResultsEvent>(OnCollectionResults).BindToApplicationLifetime();
        messageBus.Subscribe<RetroTrackSearchResultsEvent>(OnTrackResults).BindToApplicationLifetime();
    }

    public ObservableCollection<RetroCollectionSearchResultViewModel> CollectionResults { get; } = [];
    public ObservableCollection<RetroTrackSearchResultViewModel> TrackResults { get; } = [];

    public bool HasCollectionResults => CollectionResults.Count > 0;
    public bool HasTrackResults => TrackResults.Count > 0;
    public bool HasNoResults => !HasCollectionResults && !HasTrackResults;

    public void Clear()
    {
        _dispatcher.InvokeAsync(() =>
        {
            CollectionResults.Clear();
            TrackResults.Clear();
        });
    }

    private void OnCollectionResults(RetroCollectionSearchResultsEvent e)
    {
        _dispatcher.InvokeAsync(() =>
        {
            CollectionResults.Clear();
            CollectionResults.AddRange(e.Collections.Select(summary =>
            {
                var vm = new RetroCollectionSearchResultViewModel(summary);
                vm.SelectCommand.Subscribe(unit => { _ = OpenAsync(summary.Id, null); });
                return vm;
            }));
        });
    }

    private void OnTrackResults(RetroTrackSearchResultsEvent e)
    {
        _dispatcher.InvokeAsync(() =>
        {
            TrackResults.Clear();
            TrackResults.AddRange(e.Results.Select(result =>
            {
                var vm = new RetroTrackSearchResultViewModel(result.Track, result.Collection);
                vm.SelectCommand.Subscribe(unit => { _ = OpenAsync(result.Collection.Id, result.Track.Id); });
                return vm;
            }));
        });
    }

    // Hydrates the collection on demand and asks the host to open it (focused on the subsong for a
    // track result). Reuses the same loader the grid tile click uses.
    private async Task OpenAsync(Aurena.Core.TypedIds.RetroCollectionId id,
        Aurena.Core.TypedIds.TrackId? focusTrackId)
    {
        try
        {
            var trackCollection = await _collectionLoader.LoadAsync(id);
            if (trackCollection is not null)
            {
                _messageBus.Publish(new OpenCollectionEvent(trackCollection, focusTrackId));
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to open retro search result");
        }
    }
}
