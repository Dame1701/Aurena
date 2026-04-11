// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using Album.Plugin.Events;
using Album.Plugin.TrackList;
using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.Core.TypedIds;
using Audora.UI;
using Avalonia.Threading;
using DynamicData;
using Material.Icons;
using Microsoft.Extensions.Logging;
using ReactiveUI;

namespace Album.Plugin;

public class AlbumsPluginViewModel : MediaPluginViewModel
{
    private readonly string[] _articles = ["The ", "A ", "An "];

    private readonly ILogger<AlbumsPluginViewModel> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IServiceProvider _serviceProvider;
    private readonly TrackListViewModel _trackListViewModel;
    private AlbumId? _selectedAlbumId;

    public AlbumsPluginViewModel(
        IMemoryMessageBus messageBus,
        IServiceProvider serviceProvider,
        TrackListViewModel trackListViewModel,
        ILogger<AlbumsPluginViewModel> logger)
    {
        _logger = logger;
        _messageBus = messageBus;
        _trackListViewModel = trackListViewModel;
        _messageBus.Subscribe<AlbumsAddedEvent>(AlbumsAdded);
        _messageBus.Subscribe<AlbumAddedEvent>(AlbumAdded);
        _messageBus.Subscribe<AlbumUpdatedEvent>(AlbumUpdated);
        _messageBus.Subscribe<AlbumRemovedEvent>(AlbumRemoved);

        _messageBus.Subscribe<MediaEngineFileScannedEvent>(MediaFileScanned);
        _messageBus.Subscribe<MediaBrowserTrackCollectionChangedEvent>(OnTrackCollectionChanged);

        _serviceProvider = serviceProvider;
    }

    public override MaterialIconKind Icon => MaterialIconKind.Album;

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
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            try
            {
                Albums.AddRange(e.Albums
                    .Where(album => Albums.All(p => p.Album.Id != album.Id))
                    .Select(album => new AlbumGridItemViewModel(_serviceProvider, _messageBus, album)));
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Failed to add albums batch to UI");
            }

            UpdateSort();
        });
    }

    private void AlbumAdded(AlbumAddedEvent e)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            try
            {
                Albums.Add(new AlbumGridItemViewModel(_serviceProvider, _messageBus, e.Album));
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Failed to add album to UI");
            }

            UpdateSort();
        });
    }

    private void AlbumUpdated(AlbumUpdatedEvent e)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            try
            {
                var existingAlbum = Albums.SingleOrDefault(x => x.Album.Id == e.Album.Id);
                if (existingAlbum is null)
                {
                    Albums.Add(new AlbumGridItemViewModel(_serviceProvider, _messageBus, e.Album));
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
                _logger.LogError(exception, "Failed to update album in UI");
            }
        });
    }

    private void AlbumRemoved(AlbumRemovedEvent e)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            try
            {
                var existingAlbum = Albums.Single(x => x.Album.Id == e.Id);
                Albums.Remove(existingAlbum);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Failed to remove album from UI");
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
            this.RaisePropertyChanged(nameof(OperationInfo));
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
        //_albumMediaLibrary.DirectoryPath = "/home/damien/Music";
        //var path = "/Users/damien/Music/Music/Media.localized/Music";
        var path = "/home/damien/Music";
        _messageBus.Publish(new MediaLibraryScanItemsEvent(MediaLibraryIds.AlbumMediaLibraryId, path));
    }

    private void UpdateAlbumList(List<AlbumGridItemViewModel> albums)
    {
        Albums.Clear();
        Albums.AddRange(albums);
        this.RaisePropertyChanged(nameof(Albums));
    }
}