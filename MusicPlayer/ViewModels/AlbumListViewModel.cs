using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using DynamicData;
using MusicPlayer.Core.Repositories;
using ReactiveUI;
using Album = MusicPlayer.Core.Models.Album;

namespace MusicPlayer.ViewModels;

public class AlbumListViewModel : ViewModelBase
{
    private const int BatchRetrieveCount = 10;

    private readonly AlbumTrackListSwitcherViewModel _parent;
    
    public ObservableCollection<AlbumViewModel> Albums { get; } = [];
    
    public AlbumViewModel? SelectedAlbum
    {
        get => _parent.SelectedAlbum;
        set => _parent.SelectedAlbum = value;
    }
    
    public ICommand ArrangeByAlbumCommand { get; }
    
    public ICommand ArrangeByArtistCommand { get; }
    
    public ICommand ArrangeByNewestCommand { get; }
    
    public AlbumListViewModel(
        AlbumTrackListSwitcherViewModel parent, 
        IAlbumRepository albumRepository)
    {
        _parent = parent;
        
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
            .Select(a => new AlbumViewModel(this, a));

        Albums.AddRange(retrievedAlbums);
    }

    private void ArrangeByAlbum()
    {
        var sortedAlbums = Albums.OrderBy(a => a.Album.Name).ToList();
        Albums.Clear();
        Albums.AddRange(sortedAlbums);
        OnPropertyChanged(nameof(Albums));
    }

    private void ArrangeByArtist()
    {
        var sortedAlbums = Albums.OrderBy(a => a.Album.Artist).ToList();
        Albums.Clear();
        Albums.AddRange(sortedAlbums);
        OnPropertyChanged(nameof(Albums));
    }

    private void ArrangeByNewest()
    {
        
    }
}