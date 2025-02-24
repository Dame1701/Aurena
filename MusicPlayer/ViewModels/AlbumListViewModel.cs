using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using DynamicData;
using MusicPlayer.Core;
using MusicPlayer.Core.AppEventHandlers;
using MusicPlayer.Core.AppEvents;
using MusicPlayer.Core.Services;
using ReactiveUI;
using Album = MusicPlayer.Core.Models.Album;

namespace MusicPlayer.ViewModels;

public class AlbumListViewModel : ViewModelBase
{
    private readonly string[] _articles = ["The ", "A ", "An "];
    
    private readonly IAlbumService _albumService;

    public ObservableCollection<AlbumViewModel> Albums { get; } = [];
    
    public AlbumViewModel? SelectedAlbum
    {
        get => _albumService.SelectedAlbum is null ? null : new AlbumViewModel(_albumService, _albumService.SelectedAlbum);
        set => _albumService.ChangeSelectedAlbum(value?.Album);
    }
    
    public string SearchInfo { get; private set; } = string.Empty;
    
    public ICommand ArrangeByAlbumCommand { get; }
    
    public ICommand ArrangeByArtistCommand { get; }
    
    public ICommand ArrangeByYearCommand { get; }
    
    public ICommand ArrangeByNewestCommand { get; }
    
    public AlbumListViewModel(
        IAlbumService albumService,
        IMediaScanner mediaScanner,
        ISearchService searchService)
    {
        _albumService = albumService;

        var albumsAddedUpdatedApplicationEventHandler = new AlbumsAddedUpdatedAppEventHandler();
        albumsAddedUpdatedApplicationEventHandler.AlbumsAddedUpdated += AlbumsAddedUpdated;
        mediaScanner.RegisterEventHandler(albumsAddedUpdatedApplicationEventHandler);
        
        mediaScanner.GetAlbumsFromDb();
        
        ArrangeByAlbumCommand = ReactiveCommand.Create(ArrangeByAlbum);
        ArrangeByArtistCommand = ReactiveCommand.Create(ArrangeByArtist);
        ArrangeByYearCommand = ReactiveCommand.Create(ArrangeByYear);
        ArrangeByNewestCommand = ReactiveCommand.Create(ArrangeByNewest);
    }

    private void AlbumsAddedUpdated(object? sender, AlbumsAddedUpdatedEvent e)
    {
        SearchInfo = e.Albums.First().DirectoryPath;
        OnPropertyChanged(nameof(SearchInfo));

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
        OnPropertyChanged(nameof(Albums));
    }
}