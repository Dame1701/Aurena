// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive.Linq;
using Album.Plugin.Events;
using Album.Plugin.Shared;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Aurena.UI.Extensions;
using Aurena.UI.Threading;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Search;

internal class SearchResultsViewModel : ViewModelBase, ISearchResultsViewModel
{
    private readonly ILogger<SearchResultsViewModel> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private Dictionary<AlbumId, Models.Album> _albumMap = new();

    public SearchResultsViewModel(
        IMemoryMessageBus messageBus,
        IAlbumArtworkCacheService artworkCache,
        IDispatcher dispatcher,
        ILogger<SearchResultsViewModel> logger)
        : base(dispatcher)
    {
        _messageBus = messageBus;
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

        messageBus.Subscribe<AlbumSearchResultsEvent>(OnAlbumSearchResults);
        messageBus.Subscribe<TrackSearchResultsEvent>(OnTrackSearchResults);
        messageBus.Subscribe<AlbumUpdatedEvent>(OnAlbumUpdated);
        messageBus.Subscribe<DeleteAlbumRequestEvent>(OnAlbumDeleted);
    }

    public AlbumPickerViewModel AlbumPicker { get; }
    public ObservableCollection<TrackSearchResultViewModel> TrackResults { get; } = [];

    public bool HasAlbumResults => AlbumPicker.Results.Count > 0;
    public bool HasTrackResults => TrackResults.Count > 0;
    public bool HasNoAlbumOrTrackResults => !HasAlbumResults && !HasTrackResults;

    public void Clear()
    {
        RunOnUi(() =>
        {
            AlbumPicker.ClearResults();
            TrackResults.Clear();
            _albumMap.Clear();
        });
    }

    private void OnAlbumSearchResults(AlbumSearchResultsEvent e)
    {
        RunOnUi(() =>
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
        RunOnUi(() =>
        {
            try
            {
                TrackResults.ReplaceWith(e.Results.Select(r =>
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
        RunOnUi(() =>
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
        RunOnUi(() =>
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