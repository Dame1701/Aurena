// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive.Linq;
using Album.Plugin.Events;
using Album.Plugin.Shared;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.TypedIds;
using Audora.UI;
using Audora.UI.Threading;
using Avalonia.Threading;
using DynamicData;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Search;

internal class SearchResultsViewModel : ReactiveObject, ISearchResultsViewModel
{
    private readonly IDispatcher _dispatcher;
    private readonly ILogger<SearchResultsViewModel> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private Dictionary<AlbumId, Models.Album> _albumMap = new();

    public SearchResultsViewModel(
        IMemoryMessageBus messageBus,
        IAlbumArtworkCacheService artworkCache,
        IDispatcher dispatcher,
        ILogger<SearchResultsViewModel> logger)
    {
        _messageBus = messageBus;
        _dispatcher = dispatcher;
        _logger = logger;

        AlbumPicker = new AlbumPickerViewModel(artworkCache);

        AlbumPicker.Results.CollectionChanged += (_, _) =>
        {
            this.RaisePropertyChanged(nameof(HasAlbumResults));
            this.RaisePropertyChanged(nameof(HasNoAlbumOrTrackResults));
        };

        TrackResults.CollectionChanged += (_, _) =>
        {
            this.RaisePropertyChanged(nameof(HasTrackResults));
            this.RaisePropertyChanged(nameof(HasNoAlbumOrTrackResults));
        };

        AlbumPicker.WhenAnyValue(x => x.SelectedResult)
            .Where(r => r is not null)
            .Subscribe(r =>
            {
                if (_albumMap.TryGetValue(r!.Id, out var album))
                {
                    _messageBus.Publish(new OpenCollectionEvent(album));
                }

                AlbumPicker.SelectedResult = null;
            });

        messageBus.Subscribe<AlbumSearchResultsEvent>(OnAlbumSearchResults).BindToApplicationLifetime();
        messageBus.Subscribe<TrackSearchResultsEvent>(OnTrackSearchResults).BindToApplicationLifetime();
        messageBus.Subscribe<AlbumUpdatedEvent>(OnAlbumUpdated).BindToApplicationLifetime();
        messageBus.Subscribe<DeleteAlbumRequestEvent>(OnAlbumDeleted).BindToApplicationLifetime();
    }

    public AlbumPickerViewModel AlbumPicker { get; }
    public ObservableCollection<TrackSearchResultViewModel> TrackResults { get; } = [];

    public bool HasAlbumResults => AlbumPicker.Results.Count > 0;
    public bool HasTrackResults => TrackResults.Count > 0;
    public bool HasNoAlbumOrTrackResults => !HasAlbumResults && !HasTrackResults;

    public void Clear()
    {
        _dispatcher.InvokeAsync(() =>
        {
            AlbumPicker.ClearResults();
            TrackResults.Clear();
            _albumMap.Clear();
        });
    }

    private void OnAlbumSearchResults(AlbumSearchResultsEvent e)
    {
        _dispatcher.InvokeAsync(() =>
        {
            try
            {
                _albumMap = e.Albums.ToDictionary(a => a.Id);
                AlbumPicker.SetResults(e.Albums);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to populate album search results");
            }
        });
    }

    private void OnTrackSearchResults(TrackSearchResultsEvent e)
    {
        _dispatcher.InvokeAsync(() =>
        {
            try
            {
                TrackResults.Clear();
                TrackResults.AddRange(e.Results.Select(r =>
                    new TrackSearchResultViewModel(r.Track, r.Album, _messageBus)));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to populate track search results");
            }
        });
    }

    private void OnAlbumDeleted(DeleteAlbumRequestEvent e)
    {
        _dispatcher.InvokeAsync(() =>
        {
            _albumMap.Remove(e.Id);
            AlbumPicker.RemoveResult(e.Id);

            var removed = TrackResults.Where(r => r.Album.Id == e.Id).ToList();
            foreach (var r in removed)
            {
                TrackResults.Remove(r);
            }
        });
    }

    private void OnAlbumUpdated(AlbumUpdatedEvent e)
    {
        _dispatcher.InvokeAsync(() =>
        {
            if (!_albumMap.ContainsKey(e.Album.Id))
            {
                return;
            }

            _albumMap[e.Album.Id] = e.Album;
            AlbumPicker.UpdateResult(e.Album);
        });
    }
}