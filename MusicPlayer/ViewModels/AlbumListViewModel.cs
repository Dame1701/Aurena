using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive.Linq;
using System.Windows.Input;
using DynamicData;
using MusicPlayer.Core;
using MusicPlayer.Core.AppEventHandlers;
using MusicPlayer.Core.AppEvents;
using MusicPlayer.Core.Services;
using ReactiveUI;
using Album = MusicPlayer.Core.Models.Album;

namespace MusicPlayer.ViewModels;

public class AlbumListViewModel : ReactiveObject
{
    private readonly string[] _articles = ["The ", "A ", "An "];
    
    private readonly IAlbumService _albumService;
    private readonly ISearchService _searchService;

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
    
    public string SearchInfo { get; private set; } = string.Empty;
    
    public ICommand ArrangeByAlbumCommand { get; }
    
    public ICommand ArrangeByArtistCommand { get; }
    
    public ICommand ArrangeByYearCommand { get; }
    
    public ICommand ArrangeByNewestCommand { get; }
    
    public AlbumListViewModel(
        IAlbumService albumService,
        IMediaLibrary mediaLibrary,
        ISearchService searchService)
    {
        _albumService = albumService;
        _searchService = searchService;

        var albumsAddedUpdatedApplicationEventHandler = new AlbumsAddedUpdatedAppEventHandler();
        albumsAddedUpdatedApplicationEventHandler.AlbumsAddedUpdated += AlbumsAddedUpdated;
        mediaLibrary.RegisterEventHandler(albumsAddedUpdatedApplicationEventHandler);
        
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
        SearchInfo = e.Albums.First().DirectoryPath;
        this.RaisePropertyChanged(nameof(SearchInfo));

        if (e.Added)
        {
            AddAlbums(e.Albums);
        }
    }

    private void AddAlbums(params List<Album> albums)
    {
        Albums.AddRange(albums.Select(a => new AlbumViewModel(_albumService, a)));
        
        // TODO remember which sort and apply that
        ArrangeByAlbum();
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
        if (string.IsNullOrWhiteSpace(query))
        {
            return;
        }
        
        _searchService.SearchAlbums(query);
    }
}