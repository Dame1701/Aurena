using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using DynamicData;
using MusicPlayer.Core;
using MusicPlayer.Core.Repositories;
using MusicPlayer.Core.Services;
using ReactiveUI;
using Album = MusicPlayer.Core.Models.Album;

namespace MusicPlayer.ViewModels;

public class AlbumListViewModel : ViewModelBase
{
    private const int BatchRetrieveCount = 10;

    private readonly string[] _articles = ["The ", "A ", "An "];
    
    private readonly IAlbumService _albumService;

    public ObservableCollection<AlbumViewModel> Albums { get; } = [];
    
    public AlbumViewModel? SelectedAlbum
    {
        get => _albumService.SelectedAlbum is null ? null : new AlbumViewModel(_albumService, _albumService.SelectedAlbum);
        set => _albumService.ChangeSelectedAlbum(value?.Album);
    }
    
    public ICommand ArrangeByAlbumCommand { get; }
    
    public ICommand ArrangeByArtistCommand { get; }
    
    public ICommand ArrangeByNewestCommand { get; }
    
    public AlbumListViewModel(
        IAlbumService albumService,
        ISearchService searchService,
        IAlbumRepository albumRepository)
    {
        _albumService = albumService;
        
        ArrangeByAlbumCommand = ReactiveCommand.Create(ArrangeByAlbum);
        ArrangeByArtistCommand = ReactiveCommand.Create(ArrangeByArtist);
        ArrangeByNewestCommand = ReactiveCommand.Create(ArrangeByNewest);
        
        // TODO should probably go into a separate method as all this work in a constructor is bad practise
        Task.Run(async () =>
        {
            var counter = 0;
            var retrievedBatch = new List<Album>();

            await foreach (var album in albumRepository.GetAllAlbumsAsyncEnumerable())
            {
                if (counter % BatchRetrieveCount == 0)
                {
                    AddAlbumsToCollection(retrievedBatch);

                    counter = 0;
                    retrievedBatch.Clear();
                }

                retrievedBatch.Add(album);
                counter++;
            }

            if (retrievedBatch.Count > 0)
            {
                AddAlbumsToCollection(retrievedBatch);
            }
        });
    }
    
    private void AddAlbumsToCollection(List<Album> retrievedBatch)
    {
        var retrievedAlbums = retrievedBatch
            .OrderBy(x => x.Name)
            .Select(a => new AlbumViewModel(_albumService, a));

        Albums.AddRange(retrievedAlbums);
    }

    private void ArrangeByAlbum()
    {
        var sortedAlbums = Albums
            .OrderBy(a => {
                var name = a.Album.Name;
                var article = _articles.FirstOrDefault(x => name.StartsWith(x, StringComparison.CurrentCultureIgnoreCase));
                return article != null ? name[article.Length..] : name;
            })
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