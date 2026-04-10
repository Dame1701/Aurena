// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using Album.Plugin.Events;
using Audora.Core.MessageBus;
using Audora.UI;
using Avalonia.Threading;
using DynamicData;
using Microsoft.Extensions.Logging;
using ReactiveUI;

namespace Album.Plugin.Search;

public class SearchResultsViewModel : ReactiveObject, ISearchResultsViewModel
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<SearchResultsViewModel> _logger;

    public SearchResultsViewModel(
        IMemoryMessageBus messageBus,
        IServiceProvider serviceProvider,
        ILogger<SearchResultsViewModel> logger)
    {
        _messageBus = messageBus;
        _serviceProvider = serviceProvider;
        _logger = logger;

        messageBus.Subscribe<AlbumSearchResultsEvent>(OnAlbumSearchResults);
        messageBus.Subscribe<TrackSearchResultsEvent>(OnTrackSearchResults);
    }

    public ObservableCollection<AlbumGridItemViewModel> AlbumResults { get; } = [];
    public ObservableCollection<TrackSearchResultViewModel> TrackResults { get; } = [];

    public bool HasAlbumResults => AlbumResults.Count > 0;
    public bool HasTrackResults => TrackResults.Count > 0;

    public void Clear()
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            AlbumResults.Clear();
            TrackResults.Clear();
            this.RaisePropertyChanged(nameof(HasAlbumResults));
            this.RaisePropertyChanged(nameof(HasTrackResults));
        });
    }

    private void OnAlbumSearchResults(AlbumSearchResultsEvent e)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            try
            {
                AlbumResults.Clear();
                AlbumResults.AddRange(e.Albums.Select(a =>
                    new AlbumGridItemViewModel(_serviceProvider, _messageBus, a)));
                this.RaisePropertyChanged(nameof(HasAlbumResults));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to populate album search results");
            }
        });
    }

    private void OnTrackSearchResults(TrackSearchResultsEvent e)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            try
            {
                TrackResults.Clear();
                TrackResults.AddRange(e.Results.Select(r =>
                    new TrackSearchResultViewModel(r.Track, r.Album, _messageBus)));
                this.RaisePropertyChanged(nameof(HasTrackResults));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to populate track search results");
            }
        });
    }
}
