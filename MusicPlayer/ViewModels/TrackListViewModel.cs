using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using DynamicData;
using MusicPlayer.Core.Models;
using ReactiveUI;

namespace MusicPlayer.ViewModels;

public class TrackListViewModel : ViewModelBase
{
    private Album? _selectedAlbum;
    
    private readonly AlbumTrackListSwitcherViewModel _parent;

    public ObservableCollection<TrackViewModel> Tracks { get; } = [];
    
    public ICommand BackToAlbumsCommand { get; }
    
    public ICommand ItemDoubleClickedCommand { get; }

    public Album? SelectedAlbum
    {
        get => _selectedAlbum;
        set
        {
            _selectedAlbum = value;
            SetupTracks();
        }
    }

    public TrackListViewModel(AlbumTrackListSwitcherViewModel parent)
    {
        _parent = parent;
        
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

        Tracks.AddRange(_selectedAlbum.Tracks
            .OrderBy(t => t.Index)
            .Select(t => new TrackViewModel(t)));
    }
    
    private void BackToAlbums()
    {
        _parent.SelectedAlbum = null;
    }

    private void ItemDoubleClicked()
    {
        
    }
}