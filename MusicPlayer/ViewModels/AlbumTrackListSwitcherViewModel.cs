using MusicPlayer.Core.AppEvents;
using MusicPlayer.Core.MessageBus;
using MusicPlayer.Core.Services;
using MusicPlayer.Views;

namespace MusicPlayer.ViewModels;

public class AlbumTrackListSwitcherViewModel : ViewModelBase
{
    private readonly IAlbumService _albumService;

    public AlbumTrackListSwitcherViewModel(
        IMemoryMessageBus messageBus,
        IAlbumService albumService,
        AlbumListViewModel albumListViewModel,
        TrackListViewModel trackListViewModel)
    {
        _albumService = albumService;

        messageBus.Subscribe<AlbumChangedEvent>(AlbumChanged);
        
        AlbumListViewModel = albumListViewModel;
        TrackListViewModel = trackListViewModel;
    }

    public AlbumListViewModel AlbumListViewModel { get; set; }

    public TrackListViewModel TrackListViewModel { get; set; }

    public AlbumViewModel? SelectedAlbum
    {
        get => _albumService.SelectedAlbum is null
            ? null
            : new AlbumViewModel(_albumService, _albumService.SelectedAlbum);
        set => _albumService.ChangeSelectedAlbum(value?.Album);
    }
    
    public AlbumListViewType CurrentView { get; set; } = AlbumListViewType.AlbumListView;
    
    private void AlbumChanged(AlbumChangedEvent args)
    {
        if (args.NewAlbum is not null)
        {
            //TrackListViewModel.SelectedAlbum = _selectedAlbum;
            CurrentView = AlbumListViewType.TrackListView;
        }
        else
        {
            CurrentView = AlbumListViewType.AlbumListView;
        }
        
        OnPropertyChanged(nameof(CurrentView));
    }
}