using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using DynamicData;
using MusicPlayer.Core.Models;
using MusicPlayer.Core.Repositories;

namespace MusicPlayer.ViewModels;

public class AlbumListViewModel : ViewModelBase
{
    private const int BatchRetrieveCount = 10;

    public ObservableCollection<AlbumViewModel> Albums { get; } = [];

    public Album? SelectedAlbum { get; set; }
    
    public ObservableCollection<Track> Tracks { get; } = [];

    public AlbumListViewModel(IAlbumRepository albumRepository)
    {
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