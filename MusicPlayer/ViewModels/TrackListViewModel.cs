using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using DynamicData;
using MusicPlayer.Core.DomainEventHandlers.EventHandlers;
using MusicPlayer.Core.DomainEvents;
using MusicPlayer.Core.Models;
using MusicPlayer.Core.Services;
using ReactiveUI;

namespace MusicPlayer.ViewModels;

public class TrackListViewModel : ViewModelBase
{
    private readonly IAlbumService _albumService;
    
    private TrackViewModel? _selectedTrack;
    private readonly PlayerTransportViewModel _playerTransportViewModel;
    
    public ObservableCollection<TrackViewModel> Tracks { get; } = [];
    
    public ICommand BackToAlbumsCommand { get; }
    
    public ICommand ItemDoubleClickedCommand { get; }

    public TrackViewModel? SelectedTrack
    {
        get => _selectedTrack;
        set
        {
            _selectedTrack = value;
        }
    }
    
    public AlbumViewModel? SelectedAlbum
    {
        get => _albumService.SelectedAlbum is null
            ? null
            : new AlbumViewModel(_albumService, _albumService.SelectedAlbum);
    }

    public TrackListViewModel(
        IAlbumService albumService,
        PlayerTransportViewModel playerTransportViewModel)
    {
       _albumService = albumService;
       var albumChangedHandler = new AlbumChangedEventHandler();
       albumChangedHandler.AlbumChanged += RaiseAlbumChanged;    
       albumService.RegisterEventHandler(albumChangedHandler);
       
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
            _playerTransportViewModel.LoadTrack(SelectedTrack.Track);
            _playerTransportViewModel.PlayPauseCommand.Execute(null);
        }
    }
    
    private void RaiseAlbumChanged(object? sender, AlbumChangedEvent args)
    {
        if (args.NewAlbum is not null)
        {
           SetupTracks(args.NewAlbum);
        }
    }
    
    private void SetupTracks(Album? album)
    {
        Tracks.Clear();

        if (album is null)
        {
            return;
        }

        Tracks.AddRange(album.Tracks
            .OrderBy(t => t.Index)
            .Select(t => new TrackViewModel(t)));
    }
}