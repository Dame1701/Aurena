// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Reactive.Linq;
using System.Windows.Input;
using Album.Controls;
using Audora.Controls.MediaPlugins;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.ViewModels;
using Avalonia.Controls;
using Avalonia.Threading;
using DynamicData;
using Material.Icons;
using ReactiveUI;

namespace Album.Plugin;

public class AlbumsPluginViewModel : ReactiveObject, IMediaPluginViewModel, ITrackStore
{
    private readonly string[] _articles = ["The ", "A ", "An "];

    private readonly IMemoryMessageBus _messageBus;
    private readonly IServiceProvider _serviceProvider;

    public MaterialIconKind Icon => MaterialIconKind.Album;
    
    public string FriendlyName => "Albums";

    public string PluginName => "Albums";
    
    public UserControl View { get; }

    public MediaPlugin MediaPluginType => MediaPlugin.Album;

    public AlbumListSortMode SortMode { get; set; } = AlbumListSortMode.Album;

    public ObservableCollection<AlbumViewModel> Albums { get; } = [];

    private string _operationInfo = string.Empty;

    public string OperationInfo
    {
        get => _operationInfo;
        private set
        {
            this.RaiseAndSetIfChanged(ref _operationInfo, value);
            ShowOperationInfoMessage = !string.IsNullOrEmpty(value);
        }
    }

    private bool _showOperationInfoMessage;

    public bool ShowOperationInfoMessage
    {
        get => _showOperationInfoMessage;
        private set => this.RaiseAndSetIfChanged(ref _showOperationInfoMessage, value);
    }

    public ICommand ChangeSortModeCommand { get; }

    public ICommand ScanForMediaCommand { get; }

    public AlbumsPluginViewModel(
        IMemoryMessageBus messageBus,
        IServiceProvider serviceProvider)
    {
        _messageBus = messageBus;
        _messageBus.Subscribe<AlbumsAddedEvent>(AlbumsAdded);
        _messageBus.Subscribe<AlbumAddedEvent>(AlbumAdded);
        _messageBus.Subscribe<AlbumUpdatedEvent>(AlbumUpdated);
        _messageBus.Subscribe<AlbumRemovedEvent>(AlbumRemoved);

        _messageBus.Subscribe<MediaEngineFileScannedEvent>(MediaFileScanned);

        _serviceProvider = serviceProvider;
        
        ChangeSortModeCommand = ReactiveCommand.Create<AlbumListSortMode>(ApplySortMode);

        ScanForMediaCommand = ReactiveCommand.Create(ScanForMedia);

        View = new AlbumsPluginView();
        View.DataContext = this;

        this.WhenAnyValue(x => x.OperationInfo)
            .Where(msg => !string.IsNullOrEmpty(msg))
            .Throttle(TimeSpan.FromSeconds(0.1))
            .Subscribe(_ => ShowOperationInfoMessage = false);
    }

    public void GetAlbumsFromDb()
    {
        _messageBus.Publish(new MediaLibraryRequestItemsEvent(MediaLibraryIds.AlbumMediaLibraryId));
    }

    public ITrackCollection GetItem(Guid id)
    {
        return Albums
            .Where(x => x.Album.CollectionId == id)
            .Select(x => x.Album)
            .Single();
    }

    public void PerformSearch(string searchterms)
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
                    .Where(a => Albums.All(p => p.Album.Id != a.Id))
                    .Select(a => new AlbumViewModel(_serviceProvider, _messageBus, a)));
            }
            catch (Exception exception)
            {
                Debug.WriteLine(exception);
            }
            
            ApplySortMode(SortMode);
        });
    }

    private void AlbumAdded(AlbumAddedEvent e)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            try
            {
                Albums.Add(new AlbumViewModel(_serviceProvider, _messageBus, e.Album));
            }
            catch (Exception exception)
            {
                Debug.WriteLine(exception);
            }
            
            ApplySortMode(SortMode);
        });
    }

    private void AlbumUpdated(AlbumUpdatedEvent e)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            try
            {
                var existingAlbum = Albums.Single(x => x.Album.Id == e.Album.Id);
                existingAlbum.Album = e.Album;
                
                if (existingAlbum.ArtworkPath is not null)
                {
                    existingAlbum.ArtworkUpdated();
                }
                
                _messageBus.Publish(new MediaBrowserAlbumUpdatedEvent(e.Album));
            }
            catch (Exception exception)
            {
                Debug.WriteLine(exception);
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
                Debug.WriteLine(exception);
            }
        });
    }

    private void MediaFileScanned(MediaEngineFileScannedEvent e)
    {
        if (e.FilePath is not null)
        {
            OperationInfo = e.FilePath;
            this.RaisePropertyChanged(nameof(OperationInfo));
        }
    }

    private void ApplySortMode(AlbumListSortMode sortMode)
    {
        switch (sortMode)
        {
            case AlbumListSortMode.Album:
                SortByAlbum();
                break;
            case AlbumListSortMode.Artist:
                SortByArtist();
                break;
            case AlbumListSortMode.Year:
                SortByYear();
                break;
            case AlbumListSortMode.DateAdded:
                SortByDateAdded();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(sortMode), sortMode, null);
        }

        SortMode = sortMode;
        this.RaisePropertyChanged(nameof(SortMode));
    }

    private void SortByAlbum()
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

    private void SortByArtist()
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

    private void SortByDateAdded()
    {
    }

    private void SortByYear()
    {
        var sortedAlbums = Albums.OrderBy(a => a.Album.Year).ToList();
        UpdateAlbumList(sortedAlbums);
    }

    private void ScanForMedia()
    {
        //_albumMediaLibrary.DirectoryPath = "/home/damien/Music";
        //var path = "/Users/damien/Music/Music/Media.localized/Music";
        var path = "/home/damien/Music";
        _messageBus.Publish(new MediaLibraryScanItemsEvent(MediaLibraryIds.AlbumMediaLibraryId, path));
    }

    private void UpdateAlbumList(List<AlbumViewModel> albums)
    {
        Albums.Clear();
        Albums.AddRange(albums);
        this.RaisePropertyChanged(nameof(Albums));
    }
}