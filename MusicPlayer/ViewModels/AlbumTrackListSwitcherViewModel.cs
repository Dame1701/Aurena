using MusicPlayer.Core.AppEvents;
using MusicPlayer.Core.MessageBus;
using MusicPlayer.Views;
using ReactiveUI;

namespace MusicPlayer.ViewModels;

public class AlbumTrackListSwitcherViewModel : ReactiveObject
{
    public AlbumTrackListSwitcherViewModel(
        IMemoryMessageBus messageBus,
        AlbumListViewModel albumListViewModel,
        TrackListViewModel trackListViewModel)
    {
        messageBus.Subscribe<AlbumChangedEvent>(AlbumChanged);
        
        AlbumListViewModel = albumListViewModel;
        TrackListViewModel = trackListViewModel;
    }

    public AlbumListViewModel AlbumListViewModel { get; set; }

    public TrackListViewModel TrackListViewModel { get; set; }
    
    public AlbumListViewType CurrentView { get; set; } = AlbumListViewType.AlbumListView;
    
    private void AlbumChanged(AlbumChangedEvent args)
    {
        CurrentView = args.NewAlbum is not null 
            ? AlbumListViewType.TrackListView 
            : AlbumListViewType.AlbumListView;

        this.RaisePropertyChanged(nameof(CurrentView));
    }
}