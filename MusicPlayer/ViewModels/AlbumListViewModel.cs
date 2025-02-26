using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive.Linq;
using System.Windows.Input;
using DynamicData;
using MusicPlayer.Core.AppEventHandlers;
using MusicPlayer.Core.AppEvents;
using MusicPlayer.Core.Services;
using ReactiveUI;

namespace MusicPlayer.ViewModels;

public class AlbumListViewModel : ReactiveObject
{
    private readonly string[] _articles = ["The ", "A ", "An "];
    
    private readonly IAlbumService _albumService;
    private readonly IMediaLibrary _mediaLibrary;
    
    public ObservableCollection<AlbumViewModel> Albums { get; } = [];
    
    public AlbumViewModel? SelectedAlbum
    {
        get => _albumService.SelectedAlbum is null ? null : new AlbumViewModel(_albumService, _albumService.SelectedAlbum);
        set => _albumService.ChangeSelectedAlbum(value?.Album);
    }
    
    private string _searchText;
    public string SearchText
    {
        get => _searchText;
        set => this.RaiseAndSetIfChanged(ref _searchText, value);
    }
    
    public string? SearchInfo { get; private set; }
    
    public ICommand ArrangeByAlbumCommand { get; }
    
    public ICommand ArrangeByArtistCommand { get; }
    
    public ICommand ArrangeByYearCommand { get; }
    
    public ICommand ArrangeByNewestCommand { get; }
    
    public AlbumListViewModel(
        IAlbumService albumService,
        IMediaLibrary mediaLibrary)
    {
        _albumService = albumService;
        _mediaLibrary = mediaLibrary;

        var albumsAddedUpdatedApplicationEventHandler = new AlbumsAddedUpdatedAppEventHandler();
        albumsAddedUpdatedApplicationEventHandler.EventRaised += AlbumsAddedUpdated;
        mediaLibrary.RegisterEventHandler(albumsAddedUpdatedApplicationEventHandler);
        
        var mediaFileScannedAppEventHandler = new MediaFileScannedAppEventHandler();
        mediaFileScannedAppEventHandler.EventRaised += MediaFileScanned;
        mediaLibrary.RegisterEventHandler(mediaFileScannedAppEventHandler);
        
        mediaLibrary.GetAlbumsFromDb();
        
        ArrangeByAlbumCommand = ReactiveCommand.Create(ArrangeByAlbum);
        ArrangeByArtistCommand = ReactiveCommand.Create(ArrangeByArtist);
        ArrangeByYearCommand = ReactiveCommand.Create(ArrangeByYear);
        ArrangeByNewestCommand = ReactiveCommand.Create(ArrangeByNewest);
        
        this.WhenAnyValue(x => x.SearchText)
            .Throttle(TimeSpan.FromMilliseconds(300))
            .DistinctUntilChanged()
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(PerformSearch);
    }

    private void AlbumsAddedUpdated(object? sender, AlbumsAddedUpdatedEvent e)
    {
        if (e.Added)
        {
            Albums.AddRange(e.Albums.Select(a => new AlbumViewModel(_albumService, a)));
        
            // TODO remember which sort and apply that
            ArrangeByArtist();
        }
    }

    private void MediaFileScanned(object? sender, MediaFileScannedEvent e)
    {
        SearchInfo = e.FilePath;
        this.RaisePropertyChanged(nameof(SearchInfo));
    }
    
    private void ArrangeByAlbum()
    {
        var sortedAlbums = Albums
            .OrderBy(a => {
                var name = a.Album.Name;
                var article = _articles.FirstOrDefault(x => name.StartsWith(x, StringComparison.CurrentCultureIgnoreCase));
                return article != null ? name[article.Length..] : name;
            })
            .ThenBy(a => a.Album.Year)
            .ThenBy(a => a.Album.Disc)
            .ToList();
        
        UpdateAlbumList(sortedAlbums);
    }

    private void ArrangeByArtist()
    {
        var sortedAlbums = Albums
            .OrderBy(a => {
                var name = a.Album.Artist;
                var article = _articles.FirstOrDefault(x => name.StartsWith(x, StringComparison.CurrentCultureIgnoreCase));
                return article != null ? name[article.Length..] : name;
            })
            .ThenBy(a => a.Album.Year)
            .ThenBy(a => a.Album.Disc)
            .ToList();
        
        UpdateAlbumList(sortedAlbums);
    }

    private void ArrangeByNewest()
    {
       
    }
    
    private void ArrangeByYear()
    {
        var sortedAlbums = Albums.OrderBy(a => a.Album.Year).ToList();
        UpdateAlbumList(sortedAlbums);
    }

    private void UpdateAlbumList(List<AlbumViewModel> albums)
    {
        Albums.Clear();
        Albums.AddRange(albums);
        this.RaisePropertyChanged(nameof(Albums));
    }
    
    private void PerformSearch(string query)
    {
        Albums.Clear();
        _mediaLibrary.SearchAlbums(query);
    }
}