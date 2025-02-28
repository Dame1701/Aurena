using MusicPlayer.Core.AppEvents;
using MusicPlayer.Core.MessageBus;
using MusicPlayer.Core.Services;
using MusicPlayer.Views;
using ReactiveUI;

namespace MusicPlayer.ViewModels;

public class AlbumTrackListSwitcherViewModel : ReactiveObject
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly IAlbumService _albumService;

    public AlbumTrackListSwitcherViewModel(
        IMemoryMessageBus messageBus,
        IAlbumService albumService,
        AlbumListViewModel albumListViewModel,
        TrackListViewModel trackListViewModel)
    {
        _messageBus = messageBus;
        _messageBus.Subscribe<AlbumChangedEvent>(AlbumChanged);
        
        _albumService = albumService;
        
        AlbumListViewModel = albumListViewModel;
        TrackListViewModel = trackListViewModel;
    }

    public AlbumListViewModel AlbumListViewModel { get; set; }

    public TrackListViewModel TrackListViewModel { get; set; }

    public AlbumViewModel? SelectedAlbum
    {
        get => _albumService.SelectedAlbum is null
            ? null
            : new AlbumViewModel(_messageBus, _albumService, _albumService.SelectedAlbum);
        set => _albumService.ChangeSelectedAlbum(value?.Album);
    }
    
    public AlbumListViewType CurrentView { get; set; } = AlbumListViewType.AlbumListView;
    
    private void AlbumChanged(AlbumChangedEvent args)
    {
        if (args.NewAlbum is not null)
        {
            CurrentView = AlbumListViewType.TrackListView;
        }
        else
        {
            CurrentView = AlbumListViewType.AlbumListView;
        }
        
        this.RaisePropertyChanged(nameof(CurrentView));
    }
}