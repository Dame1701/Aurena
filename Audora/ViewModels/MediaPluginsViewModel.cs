// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Reactive.Linq;
using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using ReactiveUI;

namespace Audora.ViewModels;

public class MediaPluginsViewModel : ReactiveObject
{
    private readonly Dictionary<MediaPlugin, IMediaPluginViewModel> _availableMediaPanels = new();
    private IMediaPluginViewModel _selectedMediaPlugin;
    
    private MediaBrowserViewType _selectedMediaBrowserView = MediaBrowserViewType.MediaPanels;
    
    private string _searchText = string.Empty;

    public MediaPlugin SelectedMediaPlugin
    {
        get => _selectedMediaPlugin.MediaPluginType;
        set
        {
            _selectedMediaPlugin = _availableMediaPanels[value];
            ChangeSelectedMediaPanel(value);
        }
    }
    
    public ICommand ChangeMediaPanelCommand { get; }
    
    public MediaPluginsViewModel(
        IMemoryMessageBus messageBus,
        IEnumerable<IMediaPluginViewModel> mediaPanels,
        TrackListViewModel trackListViewModel,
        PlaylistEditorViewModel playlistEditorViewModel)
    {
        messageBus.Subscribe<MediaBrowserViewChangedEvent>(AlbumViewChanged);

        foreach (var mediaPanel in mediaPanels)
        {
            _availableMediaPanels.Add(mediaPanel.MediaPluginType, mediaPanel);
        }
        
        SelectedMediaPlugin = MediaPlugin.Album;
        _selectedMediaPlugin = _availableMediaPanels[SelectedMediaPlugin];
        
        AlbumsPluginViewModel = (AlbumsPluginViewModel)_availableMediaPanels[MediaPlugin.Album];
        PlaylistsPluginViewModel = (PlaylistsPluginViewModel)_availableMediaPanels[MediaPlugin.Playlist];
        TrackListViewModel = trackListViewModel;
        
        PlaylistEditorViewModel = playlistEditorViewModel;
        
        ChangeMediaPanelCommand = ReactiveCommand.Create<MediaPlugin>(ChangeSelectedMediaPanel);
        
        this.WhenAnyValue(x => x.SearchText)
            .Throttle(TimeSpan.FromMilliseconds(300))
            .DistinctUntilChanged()
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(PerformSearch);
        
        messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.MediaPanels));
    }
    
    public string SearchText
    {
        get => _searchText;
        set => this.RaiseAndSetIfChanged(ref _searchText, value);
    }
    
    public string ViewName => _availableMediaPanels[SelectedMediaPlugin].ViewName;
    
    public AlbumsPluginViewModel AlbumsPluginViewModel { get; }
    
    public PlaylistsPluginViewModel PlaylistsPluginViewModel { get; }

    public TrackListViewModel TrackListViewModel { get; }

    public PlaylistEditorViewModel PlaylistEditorViewModel { get; }
    
    public bool ShowMediaPanels => _selectedMediaBrowserView == MediaBrowserViewType.MediaPanels;
    
    public bool ShowTracks => _selectedMediaBrowserView == MediaBrowserViewType.Tracks;

    private void AlbumViewChanged(MediaBrowserViewChangedEvent args)
    {
        _selectedMediaBrowserView = args.ViewType;
        
        this.RaisePropertyChanged(nameof(ShowMediaPanels));
        this.RaisePropertyChanged(nameof(ShowTracks));
        
        this.RaisePropertyChanged(nameof(ViewName));
    }

    private void PerformSearch(string searchText)
    {
        _availableMediaPanels[SelectedMediaPlugin].PerformSearch(searchText);
    }
    
    private void ChangeSelectedMediaPanel(MediaPlugin mediaPlugin)
    {
        this.RaisePropertyChanged(nameof(ViewName));
        this.RaisePropertyChanged(nameof(SelectedMediaPlugin));
    }
}