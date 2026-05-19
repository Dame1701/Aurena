// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using Album.Plugin.Albums;
using Audora.Core.MessageBus;
using Audora.UI;
using Avalonia.Threading;
using DynamicData;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Search;

public class SearchResultsViewModel : ReactiveObject, ISearchResultsViewModel
{
    private readonly Func<Models.Album, AlbumGridItemViewModel> _albumGridItemFactory;
    private readonly ILogger<SearchResultsViewModel> _logger;
    private readonly IMemoryMessageBus _messageBus;

    public SearchResultsViewModel(
        IMemoryMessageBus messageBus,
        Func<Models.Album, AlbumGridItemViewModel> albumGridItemFactory,
        ILogger<SearchResultsViewModel> logger)
    {
        _messageBus = messageBus;
        _albumGridItemFactory = albumGridItemFactory;
        _logger = logger;

        messageBus.Subscribe<AlbumSearchResultsEvent>(OnAlbumSearchResults).BindToApplicationLifetime();
        messageBus.Subscribe<TrackSearchResultsEvent>(OnTrackSearchResults).BindToApplicationLifetime();
        messageBus.Subscribe<AlbumUpdatedEvent>(OnAlbumUpdated).BindToApplicationLifetime();
    }

    public ObservableCollection<AlbumGridItemViewModel> AlbumResults { get; } = [];
    public ObservableCollection<TrackSearchResultViewModel> TrackResults { get; } = [];

    public bool HasAlbumResults => AlbumResults.Count > 0;
    public bool HasTrackResults => TrackResults.Count > 0;
    public bool HasNoAlbumOrTrackResults => !HasAlbumResults && !HasTrackResults;

    public void Clear()
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            AlbumResults.Clear();
            TrackResults.Clear();
            this.RaisePropertyChanged(nameof(HasAlbumResults));
            this.RaisePropertyChanged(nameof(HasTrackResults));
            this.RaisePropertyChanged(nameof(HasNoAlbumOrTrackResults));
        });
    }

    private void OnAlbumSearchResults(AlbumSearchResultsEvent e)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            try
            {
                AlbumResults.Clear();
                AlbumResults.AddRange(e.Albums.Select(a => _albumGridItemFactory(a)));
                this.RaisePropertyChanged(nameof(HasAlbumResults));
                this.RaisePropertyChanged(nameof(HasNoAlbumOrTrackResults));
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
                this.RaisePropertyChanged(nameof(HasNoAlbumOrTrackResults));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to populate track search results");
            }
        });
    }

    private void OnAlbumUpdated(AlbumUpdatedEvent e)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            var existing = AlbumResults.FirstOrDefault(x => x.Album.Id == e.Album.Id);
            if (existing is not null)
            {
                existing.Album = e.Album;
            }
        });
    }
}