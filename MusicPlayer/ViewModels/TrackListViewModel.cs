using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using MusicPlayer.Core.Events;
using MusicPlayer.Core.MessageBus;
using MusicPlayer.Services;
using ReactiveUI;

namespace MusicPlayer.ViewModels;

public class TrackListViewModel : ReactiveObject
{
    private readonly IAlbumService _albumService;

    private readonly PlayerTransportViewModel _playerTransportViewModel;
    
    public ICommand BackToAlbumsCommand { get; }
    
    public ICommand ItemDoubleClickedCommand { get; }

    public TrackViewModel? SelectedTrack
    {
        get;
        set;
    }

    public AlbumViewModel? SelectedAlbum =>
        _albumService.SelectedAlbum;

    public ObservableCollection<TrackViewModel> Tracks => _albumService.Tracks;

    public TrackListViewModel(
        IMemoryMessageBus messageBus,
        IAlbumService albumService,
        PlayerTransportViewModel playerTransportViewModel)
    {
        messageBus.Subscribe<TrackChangedEvent>(TrackChanged);
        
        _albumService = albumService;
        _playerTransportViewModel = playerTransportViewModel;
        
        BackToAlbumsCommand = ReactiveCommand.Create(BackToAlbums);
        ItemDoubleClickedCommand = ReactiveCommand.Create(ItemDoubleClicked);
    }

    private void BackToAlbums()
    {
        _albumService.ChangeSelectedAlbum(null);
    }

    private void ItemDoubleClicked()
    {
        if (SelectedTrack is not null)
        {
            _albumService.SelectedTrack = SelectedTrack;
            _playerTransportViewModel.LoadTrack(SelectedTrack.Track);
            _playerTransportViewModel.PlayPauseCommand.Execute(null);
        }
    }

    private void TrackChanged(TrackChangedEvent e)
    {
        SelectedTrack = Tracks.FirstOrDefault(t => t.Track.Id == e.NewTrack?.Id);
        this.RaisePropertyChanged(nameof(SelectedTrack));
    }
}