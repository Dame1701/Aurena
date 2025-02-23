using DomainEventImplementation.DomainEvents;
using DomainEventImplementation.EventHandlers;
using MusicPlayer.Core.Services;
using MusicPlayer.Views;

namespace MusicPlayer.ViewModels;

public class AlbumTrackListSwitcherViewModel : ViewModelBase
{
    private readonly IAlbumService _albumService;
    
    public AlbumTrackListSwitcherViewModel(
        IAlbumService albumService,
        AlbumListViewModel albumListViewModel,
        TrackListViewModel trackListViewModel)
    {
        _albumService = albumService;

        var albumChangedHandler = new AlbumChangedEventHandler();
        albumChangedHandler.AlbumChanged += RaiseAlbumChanged;    
        albumService.RegisterEventHandler(albumChangedHandler);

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
    
    private void RaiseAlbumChanged(object? sender, AlbumChangedEvent args)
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

/*
public AlbumViewModel? SelectedAlbum
{
    get => _albumService.SelectedAlbum;
    set
    {
        _selectedAlbum = value;

        if (_selectedAlbum is not null)
        {
            TrackListViewModel.SelectedAlbum = _selectedAlbum;
            CurrentView = AlbumListViewType.TrackListView;
        }
        else
        {
            TrackListViewModel.SelectedAlbum = null;
            CurrentView = AlbumListViewType.AlbumListView;
        }

        OnPropertyChanged(nameof(CurrentView));
    }
}

public AlbumListViewType CurrentView { get; set; } = AlbumListViewType.AlbumListView;
*/