using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using DynamicData;
using Microsoft.Extensions.DependencyInjection;
using MusicPlayer.Core.AppEvents;
using MusicPlayer.Core.MessageBus;
using MusicPlayer.Core.Models;
using MusicPlayer.Core.Services;
using ReactiveUI;

namespace MusicPlayer.ViewModels;

public class TrackListViewModel : ReactiveObject
{
    private readonly IServiceProvider _serviceProvider;
    
    private readonly IAlbumService _albumService;

    private readonly PlayerTransportViewModel _playerTransportViewModel;
    
    public ObservableCollection<TrackViewModel> Tracks { get; } = [];
    
    public ICommand BackToAlbumsCommand { get; }
    
    public ICommand ItemDoubleClickedCommand { get; }

    public TrackViewModel? SelectedTrack { get; set; }

    public AlbumViewModel? SelectedAlbum =>
        _albumService.SelectedAlbum is null
            ? null
            : CreateAlbumViewModel(_albumService.SelectedAlbum);

    private AlbumViewModel CreateAlbumViewModel(Album album)
    {
        var viewModel = _serviceProvider.GetRequiredService<AlbumViewModel>();
        viewModel.Album = album;  
        return viewModel;
    }

    
    public TrackListViewModel(
        IServiceProvider serviceProvider,
        IMemoryMessageBus messageBus,
        IAlbumService albumService,
        PlayerTransportViewModel playerTransportViewModel)
    {
        messageBus.Subscribe<AlbumChangedEvent>(AlbumChanged);
        
        _serviceProvider = serviceProvider;
        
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