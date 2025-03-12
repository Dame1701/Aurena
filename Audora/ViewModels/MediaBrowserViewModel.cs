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
    private MediaBrowserViewType _currentMediaCollection = MediaBrowserViewType.MediaCollections;
 
    private string _searchText = string.Empty;

    private IMediaPanelViewModel? _selectedMediaCollection;
    
    public MediaBrowserViewModel(
        IMemoryMessageBus messageBus,
        AlbumPanelViewModel albumPanelViewModel,
        PlaylistPanelViewModel playlistPanelViewModel,
        TrackListViewModel trackListViewModel,
        PlaylistEditorViewModel playlistEditorViewModel)
    {
        messageBus.Subscribe<MediaBrowserViewChangedEvent>(AlbumViewChanged);

        AlbumPanelViewModel = albumPanelViewModel;
        PlaylistPanelViewModel = playlistPanelViewModel;
        TrackListViewModel = trackListViewModel;
        
        PlaylistEditorViewModel = playlistEditorViewModel;
        
        this.WhenAnyValue(x => x.SearchText)
            .Throttle(TimeSpan.FromMilliseconds(300))
            .DistinctUntilChanged()
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(PerformSearch);
        
        messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.MediaCollections));
    }
    
    public string SearchText
    {
        get => _searchText;
        set => this.RaiseAndSetIfChanged(ref _searchText, value);
    }
    
    public string? ViewName => _selectedMediaCollection?.ViewName;
    
    public AlbumPanelViewModel AlbumPanelViewModel { get; }
    
    public PlaylistPanelViewModel PlaylistPanelViewModel { get; }

    public TrackListViewModel TrackListViewModel { get; }

    public PlaylistEditorViewModel PlaylistEditorViewModel { get; }
    
    public bool ShowMediaCollections => _currentMediaCollection == MediaBrowserViewType.MediaCollections;
    
    public bool ShowTracks => _currentMediaCollection == MediaBrowserViewType.Tracks;

    private void AlbumViewChanged(MediaBrowserViewChangedEvent args)
    {
        _currentMediaCollection = args.ViewType;

        _selectedMediaCollection = _currentMediaCollection switch
        {
            MediaBrowserViewType.MediaCollections => AlbumPanelViewModel,
            _ => null
        };

        this.RaisePropertyChanged(nameof(ShowMediaCollections));
        this.RaisePropertyChanged(nameof(ShowTracks));
        
        this.RaisePropertyChanged(nameof(ViewName));
    }

    private void PerformSearch(string searchText)
    {
        _selectedMediaCollection?.PerformSearch(searchText);
    }
}