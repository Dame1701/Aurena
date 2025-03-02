using MusicPlayer.Core.Events;
using MusicPlayer.Core.MessageBus;
using MusicPlayer.Events;
using MusicPlayer.Models;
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
        messageBus.Subscribe<AlbumViewChangedEvent>(AlbumViewChanged);
        
        AlbumListViewModel = albumListViewModel;
        TrackListViewModel = trackListViewModel;
    }

    public AlbumListViewModel AlbumListViewModel { get; set; }

    public TrackListViewModel TrackListViewModel { get; set; }

    public AlbumTrackListView CurrentTrackListView { get; private set; } = AlbumTrackListView.Album;
    
    private void AlbumChanged(AlbumChangedEvent args)
    {
        this.RaisePropertyChanged(nameof(CurrentTrackListView));
    }

    private void AlbumViewChanged(AlbumViewChangedEvent args)
    {
        CurrentTrackListView = args.NewTrackListView;
        this.RaisePropertyChanged(nameof(CurrentTrackListView));
    }
}