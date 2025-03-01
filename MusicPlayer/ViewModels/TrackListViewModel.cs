using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using DynamicData;
using MusicPlayer.Core.Events;
using MusicPlayer.Core.MessageBus;
using MusicPlayer.Core.Models;
using MusicPlayer.Services;
using ReactiveUI;

namespace MusicPlayer.ViewModels;

public class TrackListViewModel : ReactiveObject
{
    private readonly IAlbumService _albumService;

    private readonly PlayerTransportViewModel _playerTransportViewModel;
    
    private TrackViewModel? _selectedTrack;
    
    public ObservableCollection<TrackViewModel> Tracks { get; } = [];
    
    public ICommand BackToAlbumsCommand { get; }
    
    public ICommand ItemDoubleClickedCommand { get; }

    public TrackViewModel? SelectedTrack
    {
        get => _selectedTrack;
        set
        {
            _selectedTrack = value;
            _albumService.SelectedTrack = _selectedTrack;
        }
    }

    public AlbumViewModel? SelectedAlbum =>
        _albumService.SelectedAlbum;
    
    public TrackListViewModel(
        IMemoryMessageBus messageBus,
        IAlbumService albumService,
        PlayerTransportViewModel playerTransportViewModel)
    {
        _albumService = albumService;
        _playerTransportViewModel = playerTransportViewModel;

        messageBus.Subscribe<AlbumChangedEvent>(AlbumChanged);
        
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
    
    private void AlbumChanged(AlbumChangedEvent args)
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