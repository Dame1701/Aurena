// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Reactive.Linq;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using ReactiveUI;

namespace Audora.ViewModels;

public class MediaBrowserViewModel : ReactiveObject
{
    private MediaBrowserViewType _currentViewType = MediaBrowserViewType.Albums;
 
    private string _searchText = string.Empty;

    private IMediaListViewModel? _selectedMediaList;
    
    public MediaBrowserViewModel(
        IMemoryMessageBus messageBus,
        AlbumListViewModel albumListViewModel,
        PlaylistListViewModel playlistListViewModel,
        TrackListViewModel trackListViewModel,
        PlaylistEditorViewModel playlistEditorViewModel)
    {
        messageBus.Subscribe<MediaBrowserViewChangedEvent>(AlbumViewChanged);

        AlbumListViewModel = albumListViewModel;
        PlaylistListViewModel = playlistListViewModel;
        TrackListViewModel = trackListViewModel;
        
        PlaylistEditorViewModel = playlistEditorViewModel;
        
        this.WhenAnyValue(x => x.SearchText)
            .Throttle(TimeSpan.FromMilliseconds(300))
            .DistinctUntilChanged()
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(PerformSearch);
        
        messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.Albums));
    }
    
    public string SearchText
    {
        get => _searchText;
        set => this.RaiseAndSetIfChanged(ref _searchText, value);
    }
    
    public string? ViewName => _selectedMediaList?.ViewName;
    
    public AlbumListViewModel AlbumListViewModel { get; }
    
    public PlaylistListViewModel PlaylistListViewModel { get; }

    public TrackListViewModel TrackListViewModel { get; }

    public PlaylistEditorViewModel PlaylistEditorViewModel { get; }
    
    public bool ShowAlbums => _currentViewType == MediaBrowserViewType.Albums;

    public bool ShowPlaylists => _currentViewType == MediaBrowserViewType.Playlists;
    
    public bool ShowTracks => _currentViewType == MediaBrowserViewType.Tracks;

    private void AlbumViewChanged(MediaBrowserViewChangedEvent args)
    {
        _currentViewType = args.ViewType;

        _selectedMediaList = _currentViewType switch
        {
            MediaBrowserViewType.Albums => AlbumListViewModel,
            MediaBrowserViewType.Playlists => PlaylistListViewModel,
            _ => null
        };

        this.RaisePropertyChanged(nameof(ShowAlbums));
        this.RaisePropertyChanged(nameof(ShowPlaylists));
        this.RaisePropertyChanged(nameof(ShowTracks));
        
        this.RaisePropertyChanged(nameof(ViewName));
    }

    private void PerformSearch(string searchText)
    {
        _selectedMediaList?.PerformSearch(searchText);
    }
}