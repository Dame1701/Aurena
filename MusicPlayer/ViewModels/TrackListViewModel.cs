using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using DynamicData;
using MusicPlayer.Core.Models;
using ReactiveUI;

namespace MusicPlayer.ViewModels;

public class TrackListViewModel : ViewModelBase
{
    private AlbumViewModel? _selectedAlbum;
    private TrackViewModel? _selectedTrack;
    
    private readonly AlbumTrackListSwitcherViewModel _parent;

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
        get => _selectedAlbum;
        set
        {
            _selectedAlbum = value;
            SetupTracks();
        }
    }

    public TrackListViewModel(
        AlbumTrackListSwitcherViewModel parent,
        PlayerTransportViewModel playerTransportViewModel)
    {
        _parent = parent;
        _playerTransportViewModel = playerTransportViewModel;
        
        BackToAlbumsCommand = ReactiveCommand.Create(BackToAlbums);
        ItemDoubleClickedCommand = ReactiveCommand.Create(ItemDoubleClicked);
    }

    private void SetupTracks()
    {
        Tracks.Clear();

        if (_selectedAlbum is null)
        {
            return;
        }

        Tracks.AddRange(_selectedAlbum.Album.Tracks
            .OrderBy(t => t.Index)
            .Select(t => new TrackViewModel(t)));
    }
    
    private void BackToAlbums()
    {
        _parent.SelectedAlbum = null;
    }

    private void ItemDoubleClicked()
    {
        if (SelectedTrack is not null)
        {
            _playerTransportViewModel.LoadTrack(SelectedTrack.Track);
            _playerTransportViewModel.PlayPauseCommand.Execute(null);
        }
    }
}