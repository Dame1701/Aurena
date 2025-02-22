using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using DynamicData;
using MusicPlayer.Core.Repositories;
using MusicPlayer.Views;
using Album = MusicPlayer.Core.Models.Album;

namespace MusicPlayer.ViewModels;

public class AlbumListViewModel : ViewModelBase
{
    private const int BatchRetrieveCount = 10;

    private Album? _selectedAlbum;
    
    public ObservableCollection<AlbumViewModel> Albums { get; } = [];

    public TrackListViewModel Tracks { get; init; }
    
    public Album? SelectedAlbum
    {
        get => _selectedAlbum;
        set
        {
            _selectedAlbum = value;
            Tracks.SelectedAlbum = value;
        }
    }
    
    public AlbumListViewModel(IAlbumRepository albumRepository)
    {
        Tracks = new TrackListViewModel();
        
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
}