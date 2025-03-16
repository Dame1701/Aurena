// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Services;
using Audora.Views;
using Avalonia.Controls;
using Avalonia.Threading;
using DynamicData;
using Microsoft.Extensions.DependencyInjection;
using ReactiveUI;

namespace Audora.ViewModels;

public class PlaylistsPluginViewModel : ReactiveObject, IMediaPluginViewModel
{
    private string _searchText = string.Empty;
    
    private readonly IMemoryMessageBus _messageBus;
    private readonly IPlaylistMediaLibrary _playlistMediaLibrary;
    private readonly IServiceProvider _serviceProvider;
    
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
        IPlaylistMediaLibrary playlistMediaLibrary,
        IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
        
        _playlistMediaLibrary = playlistMediaLibrary;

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

    public void PerformSearch(string query)
    {
    }
    
    public void GetPlaylistsFromDb()
    {
        _playlistMediaLibrary.GetPlaylistsFromDb();
    }
    
    private void PlaylistsAdded(PlaylistsAddedEvent e)
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            Playlists.AddRange(e.Playlists.Select(a =>
            {
                var viewModel = _serviceProvider.GetRequiredService<PlaylistViewModel>();
                viewModel.Playlist = a;
                return viewModel;
            }));
        });
    }

    private void PlaylistAdded(PlaylistAddedEvent e)
    {
        
    }
    
    private void PlaylistUpdated(PlaylistUpdatedEvent e)
    {
        var existingPlaylist = Playlists.Single(x => x.Playlist.Id == e.Playlist.Id);
        existingPlaylist.Playlist = e.Playlist;
    }
    
    private void PlaylistRemoved(PlaylistRemovedEvent e)
    {
        var existingAlbum = Playlists.Single(x => x.Playlist.Id == e.Id);
        Playlists.Remove(existingAlbum);
    }

    private void ApplySortMode(AlbumListSortMode sortMode)
    {
        
    }

    private void ScanForMedia()
    {
        
    }
}