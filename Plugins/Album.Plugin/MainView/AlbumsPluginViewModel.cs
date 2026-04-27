// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using Album.Plugin.Events;
using Album.Plugin.TrackList;
using Audora.Core.Events;
using Audora.Core.Extensions;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.Core.TypedIds;
using Audora.UI;
using Audora.UI.Icons;
using Avalonia.Threading;
using DynamicData;
using Material.Icons;
using Microsoft.Extensions.Logging;
using ReactiveUI;

namespace Album.Plugin;

public class AlbumsPluginViewModel : MediaPluginViewModel
{
    private readonly Func<Models.Album, AlbumGridItemViewModel> _albumGridItemFactory;
    private readonly string[] _articles = ["The ", "A ", "An "];
    private readonly IDispatcher _dispatcher;
    private readonly ILogger<AlbumsPluginViewModel> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly TrackListViewModel _trackListViewModel;
    private AlbumId? _selectedAlbumId;

    public AlbumsPluginViewModel(
        IMemoryMessageBus messageBus,
        Func<Models.Album, AlbumGridItemViewModel> albumGridItemFactory,
        TrackListViewModel trackListViewModel,
        IDispatcher dispatcher,
        ILogger<AlbumsPluginViewModel> logger,
        IEnumerable<ILibraryScanAction> libraryScanActions)
    {
        _logger = logger;
        _dispatcher = dispatcher;
        _messageBus = messageBus;
        _albumGridItemFactory = albumGridItemFactory;
        _trackListViewModel = trackListViewModel;
        ScanActions = libraryScanActions.Select(a => new LibraryScanActionViewModel(a)).ToList();
        _messageBus.Subscribe<AlbumsAddedEvent>(AlbumsAdded).BindToApplicationLifetime();
        _messageBus.Subscribe<AlbumAddedEvent>(AlbumAdded).BindToApplicationLifetime();
        _messageBus.Subscribe<AlbumUpdatedEvent>(AlbumUpdated).BindToApplicationLifetime();
        _messageBus.Subscribe<AlbumRemovedEvent>(AlbumRemoved).BindToApplicationLifetime();

        _messageBus.Subscribe<MediaEngineFileScannedEvent>(MediaFileScanned).BindToApplicationLifetime();
        _messageBus.Subscribe<MediaBrowserTrackCollectionChangedEvent>(OnTrackCollectionChanged)
            .BindToApplicationLifetime();
    }

    public IReadOnlyList<LibraryScanActionViewModel> ScanActions { get; }

    public override IconDescriptor Icon => MaterialIconKind.Album;

    public override string FriendlyName => "Albums";

    public override string PluginName => "Albums";

    public override IPluginDetailsViewModel DetailsViewModel => _trackListViewModel;

    public override bool SupportsSearch => true;

    public ObservableCollection<AlbumGridItemViewModel> Albums { get; } = [];

    protected override Task InitialiseAsync()
    {
        _messageBus.Publish(new MediaLibraryRequestItemsEvent(MediaLibraryIds.AlbumMediaLibraryId));
        return Task.CompletedTask;
    }

    public override void PerformSearch(string searchterms)
    {
        Albums.Clear();
        _messageBus.Publish(new MediaLibrarySearchItemsEvent(MediaLibraryIds.AlbumMediaLibraryId, searchterms));
    }

    private void AlbumsAdded(AlbumsAddedEvent e)
    {
        _dispatcher.Post(() =>
        {
            try
            {
                Albums.AddRange(e.Albums
                    .Where(album => Albums.All(p => p.Album.Id != album.Id))
                    .Select(album => _albumGridItemFactory(album)));
            }
            catch (Exception exception)
            {
                _logger.LogUiOperationFailed("add albums batch", exception);
            }

            UpdateSort();
        });
    }

    private void AlbumAdded(AlbumAddedEvent e)
    {
        _dispatcher.Post(() =>
        {
            try
            {
                Albums.Add(_albumGridItemFactory(e.Album));
            }
            catch (Exception exception)
            {
                _logger.LogUiOperationFailed("add album", exception);
            }

            UpdateSort();
        });
    }

    private void AlbumUpdated(AlbumUpdatedEvent e)
    {
        _dispatcher.Post(() =>
        {
            try
            {
                var existingAlbum = Albums.SingleOrDefault(x => x.Album.Id == e.Album.Id);
                if (existingAlbum is null)
                {
                    Albums.Add(_albumGridItemFactory(e.Album));
                    UpdateSort();
                    return;
                }

                existingAlbum.Album = e.Album;

                if (existingAlbum.ArtworkPath is not null)
                {
                    existingAlbum.ArtworkUpdated();
                }

                if (_selectedAlbumId == e.Album.Id)
                {
                    _messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(e.Album));
                }
            }
            catch (Exception exception)
            {
                _logger.LogUiOperationFailed("update album", exception);
            }
        });
    }

    private void AlbumRemoved(AlbumRemovedEvent e)
    {
        _dispatcher.Post(() =>
        {
            try
            {
                var existingAlbum = Albums.Single(x => x.Album.Id == e.Id);
                Albums.Remove(existingAlbum);
            }
            catch (Exception exception)
            {
                _logger.LogUiOperationFailed("remove album", exception);
            }
        });
    }

    private void OnTrackCollectionChanged(MediaBrowserTrackCollectionChangedEvent e)
    {
        _selectedAlbumId = e.TrackCollection is Models.Album album ? album.Id : null;
    }

    private void MediaFileScanned(MediaEngineFileScannedEvent e)
    {
        if (e.FilePath is not null)
        {
            OperationInfo = e.FilePath;
        }
    }

    protected override void SortByAlbum()
    {
        var sortedAlbums = Albums
            .OrderBy(a =>
            {
                var name = a.Album.Name;
                var article =
                    _articles.FirstOrDefault(x => name.StartsWith(x, StringComparison.CurrentCultureIgnoreCase));
                return article != null ? name[article.Length..] : name;
            })
            .ThenBy(a => a.Album.Year)
            .ThenBy(a => a.Album.Disc)
            .ToList();

        UpdateAlbumList(sortedAlbums);
    }

    protected override void SortByArtist()
    {
        var sortedAlbums = Albums
            .OrderBy(a =>
            {
                var name = a.Album.Artist;
                var article =
                    _articles.FirstOrDefault(x => name.StartsWith(x, StringComparison.CurrentCultureIgnoreCase));
                return article != null ? name[article.Length..] : name;
            })
            .ThenBy(a => a.Album.Year)
            .ThenBy(a => a.Album.Disc)
            .ToList();

        UpdateAlbumList(sortedAlbums);
    }

    protected override void SortByDateAdded()
    {
    }

    protected override void SortByYear()
    {
        var sortedAlbums = Albums.OrderBy(a => a.Album.Year).ToList();
        UpdateAlbumList(sortedAlbums);
    }

    protected override void ScanForMedia()
    {
        _messageBus.Publish(new MediaLibraryScanItemsEvent(MediaLibraryIds.AlbumMediaLibraryId));
    }

    private void UpdateAlbumList(List<AlbumGridItemViewModel> albums)
    {
        Albums.Clear();
        Albums.AddRange(albums);
        this.RaisePropertyChanged(nameof(Albums));
    }
}