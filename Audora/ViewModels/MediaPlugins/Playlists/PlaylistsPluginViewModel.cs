// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Views;
using Avalonia.Controls;
using Avalonia.Threading;
using DynamicData;
using ReactiveUI;

namespace Audora.ViewModels;

public class PlaylistsPluginViewModel : ReactiveObject, IPlaylistMediaPluginViewModel
{
    private string _searchText = string.Empty;
    
    private readonly IMemoryMessageBus _messageBus;
    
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

    public PlaylistsPluginViewModel(IMemoryMessageBus messageBus)
    {
        _messageBus = messageBus;
        _messageBus.Subscribe<PlaylistsAddedEvent>(PlaylistsAdded);
        _messageBus.Subscribe<PlaylistAddedEvent>(PlaylistAdded);
        _messageBus.Subscribe<PlaylistUpdatedEvent>(PlaylistUpdated);
        _messageBus.Subscribe<PlaylistRemovedEvent>(PlaylistRemoved);
        
        ChangeSortModeCommand = ReactiveCommand.Create<AlbumListSortMode>(ApplySortMode);

        ScanForMediaCommand = ReactiveCommand.Create(ScanForMedia);
        
        View = new PlaylistsPluginView();
        View.DataContext = this;
    }

    public void PerformSearch(string searchterms)
    {
    }
    
    public void GetPlaylistsFromDb()
    {
        _messageBus.Publish(new MediaLibraryRequestItemsEvent(MediaLibraryIds.PlaylistMediaLibraryId));
    }
    
    public ITrackCollection GetItem(Guid id)
    {
        return Playlists
            .Where(x => x.Playlist.CollectionId == id)
            .Select(x => x.Playlist)
            .Single();
    }

    private void PlaylistsAdded(PlaylistsAddedEvent e)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            Playlists.AddRange(e.Playlists
                .Where(a => Playlists.All(p => p.Playlist.Id != a.Id))
                .Select(a => new PlaylistViewModel(_messageBus, null, a)));
        });
    }

    private void PlaylistAdded(PlaylistAddedEvent e)
    {
        Playlists.Add(new PlaylistViewModel(_messageBus, null, e.Playlist));
    }
    
    private void PlaylistUpdated(PlaylistUpdatedEvent e)
    {
        //var existingPlaylist = Playlists.Single(x => x.Playlist.Id == e.Playlist.Id);
        //existingPlaylist.Playlist = e.Playlist;
    }
    
    private void PlaylistRemoved(PlaylistRemovedEvent e)
    {
        var existingPlaylist = Playlists.Single(x => x.Playlist.Id == e.Id);
        Playlists.Remove(existingPlaylist);
    }

    private void ApplySortMode(AlbumListSortMode sortMode)
    {
        
    }

    private void ScanForMedia()
    {
        
    }
}