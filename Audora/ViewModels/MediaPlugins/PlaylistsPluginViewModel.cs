// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Services;
using Audora.Views;
using Avalonia.Controls;
using ReactiveUI;

namespace Audora.ViewModels;

public class PlaylistsPluginViewModel : ReactiveObject, IMediaPluginViewModel
{
    private string _searchText = string.Empty;
    
    private readonly IMemoryMessageBus _messageBus;
    private readonly IMediaLibrary _mediaLibrary;

    public string ViewName => "Playlists";
    
    public UserControl View { get; }
    
    public MediaPlugin MediaPluginType => MediaPlugin.Playlist;

    public AlbumListSortMode SortMode { get; set; } = AlbumListSortMode.Album;

    public ObservableCollection<PlaylistViewModel> Playlists { get; } = [];

    public string SearchText
    {
        get => _searchText;
        set => this.RaiseAndSetIfChanged(ref _searchText, value);
    }

    public string? OperationInfo { get; private set; }

    public ICommand ChangeSortModeCommand { get; }

    public ICommand ScanForMediaCommand { get; }
    
    public PlaylistsPluginViewModel(
        IMemoryMessageBus messageBus,
        IMediaLibrary mediaLibrary)
    {
        _mediaLibrary = mediaLibrary;

        _messageBus = messageBus;
        _messageBus.Subscribe<PlaylistsAddedEvent>(PlaylistsAdded);
        _messageBus.Subscribe<PlaylistAddedEvent>(PlaylistAdded);
        _messageBus.Subscribe<PlaylistUpdatedEvent>(PlaylistUpdated);
        _messageBus.Subscribe<PlaylistRemovedEvent>(PlaylistRemoved);
        
        ChangeSortModeCommand = ReactiveCommand.Create<AlbumListSortMode>(ApplySortMode);

        View = new PlaylistsPluginView();
        View.DataContext = this;
    }

    public void PerformSearch(string query)
    {
        Playlists.Clear();
        _mediaLibrary.SearchAlbums(query);
    }
    
    public void GetItemsFromDb()
    {
        _mediaLibrary.GetAlbumsFromDb();
    }

    private void PlaylistsAdded(PlaylistsAddedEvent e)
    {
       
    }

    private void PlaylistAdded(PlaylistAddedEvent e)
    {
        
    }
    
    private void PlaylistUpdated(PlaylistUpdatedEvent e)
    {
        var existingPlaylist = Playlists.Single(x => x.Playlist.Id == e.Playlist.Id);
        existingPlaylist.Playlist = e.Playlist;
        
        //_messageBus.Publish(new MediaBrowserAlbumUpdatedEvent(e.Album));
    }
    
    private void PlaylistRemoved(PlaylistRemovedEvent e)
    {
        var existingAlbum = Playlists.Single(x => x.Playlist.Id == e.Id);
        Playlists.Remove(existingAlbum);
    }
    
    private void ApplySortMode(AlbumListSortMode sortMode)
    {
        switch (sortMode)
        {
            case AlbumListSortMode.Album:
                SortByAlbum();
                break;
            case AlbumListSortMode.Artist:
                SortByArtist();
                break;
            case AlbumListSortMode.Year:
                SortByYear();
                break;
            case AlbumListSortMode.DateAdded:
                SortByDateAdded();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(sortMode), sortMode, null);
        }
        
        SortMode = sortMode;
        this.RaisePropertyChanged(nameof(SortMode));
    }
    
    private void SortByAlbum()
    {
        
    }

    private void SortByArtist()
    {
        
    }

    private void SortByDateAdded()
    {
    }

    private void SortByYear()
    {
        
    }

    private void UpdateAlbumList(List<AlbumViewModel> albums)
    {
        
    }
}