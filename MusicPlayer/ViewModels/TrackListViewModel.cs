using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using MusicPlayer.Core.Models;
using MusicPlayer.Core.Repositories;

namespace MusicPlayer.ViewModels;

public class TrackListViewModel
{
    private Album? _selectedAlbum;
    private readonly IAlbumRepository _albumRepository;

    public ObservableCollection<TrackListViewModel> Tracks { get; } = [];

    public Album? SelectedAlbum
    {
        get => _selectedAlbum;
        set
        {
            if (_selectedAlbum != value)
            {
                _selectedAlbum = value;
                
                // Do something when SelectedAlbum changes
                LoadTracksForAlbum();
            }
        }
    }

    public TrackListViewModel(IAlbumRepository albumRepository)
    {
        _albumRepository = albumRepository;
    }

    private void LoadTracksForAlbum()
    {
       
    }
}