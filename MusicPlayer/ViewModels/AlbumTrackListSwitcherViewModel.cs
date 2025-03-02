using MusicPlayer.Core.Events;
using MusicPlayer.Core.MessageBus;
using MusicPlayer.Core.Models;
using MusicPlayer.Services;
using ReactiveUI;

namespace MusicPlayer.ViewModels;

public class AlbumTrackListSwitcherViewModel : ReactiveObject
{
    public AlbumTrackListSwitcherViewModel(
        IMemoryMessageBus messageBus,
        IAlbumService albumService,
        AlbumListViewModel albumListViewModel,
        TrackListViewModel trackListViewModel)
    {
        messageBus.Subscribe<AlbumChangedEvent>(AlbumChanged);
        messageBus.Subscribe<AlbumViewChangedEvent>(AlbumViewChanged);
        
        AlbumListViewModel = albumListViewModel;
        TrackListViewModel = trackListViewModel;
    }

    public AlbumListViewModel AlbumListViewModel { get; set; }

    public TrackListViewModel TrackListViewModel { get; set; }

    public AlbumView CurrentView { get; private set; } = AlbumView.AlbumList;
    
    private void AlbumChanged(AlbumChangedEvent args)
    {
        this.RaisePropertyChanged(nameof(CurrentView));
    }

    private void AlbumViewChanged(AlbumViewChangedEvent args)
    {
        CurrentView = args.NewView;
        this.RaisePropertyChanged(nameof(CurrentView));
    }
}