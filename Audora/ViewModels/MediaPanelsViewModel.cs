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

public class MediaPanelsViewModel : ReactiveObject
{
    private readonly Dictionary<MediaPanel, IMediaPanelViewModel> _availableMediaPanels = new();
    private IMediaPanelViewModel _selectedMediaPanel;
    
    private MediaBrowserViewType _selectedMediaBrowserView = MediaBrowserViewType.MediaPanels;
    
    private string _searchText = string.Empty;

    public MediaPanel SelectedMediaPanel
    {
        get => _selectedMediaPanel.MediaPanelType;
        set
        {
            _selectedMediaPanel = _availableMediaPanels[value];
            ChangeSelectedMediaPanel(value);
        }
    }
    
    public ICommand ChangeMediaPanelCommand { get; }
    
    public MediaPanelsViewModel(
        IMemoryMessageBus messageBus,
        AlbumsPanelViewModel albumsPanelViewModel,
        PodcastsPanelViewModel podcastsPanelViewModel,
        PlaylistsPanelViewModel playlistsPanelViewModel,
        TrackListViewModel trackListViewModel,
        PlaylistEditorViewModel playlistEditorViewModel)
    {
        messageBus.Subscribe<MediaBrowserViewChangedEvent>(AlbumViewChanged);
        
        _availableMediaPanels.Add(MediaPanel.Albums, albumsPanelViewModel);
        _availableMediaPanels.Add(MediaPanel.Podcasts, podcastsPanelViewModel);
        _availableMediaPanels.Add(MediaPanel.Playlists, playlistsPanelViewModel);
        
        SelectedMediaPanel = MediaPanel.Albums;
        _selectedMediaPanel = _availableMediaPanels[SelectedMediaPanel];
        
        AlbumsPanelViewModel = albumsPanelViewModel;
        PlaylistsPanelViewModel = playlistsPanelViewModel;
        TrackListViewModel = trackListViewModel;
        
        PlaylistEditorViewModel = playlistEditorViewModel;
        
        ChangeMediaPanelCommand = ReactiveCommand.Create<MediaPanel>(ChangeSelectedMediaPanel);
        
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
    
    public string ViewName => _availableMediaPanels[SelectedMediaPanel].ViewName;
    
    public AlbumsPanelViewModel AlbumsPanelViewModel { get; }
    
    public PlaylistsPanelViewModel PlaylistsPanelViewModel { get; }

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
        _availableMediaPanels[SelectedMediaPanel].PerformSearch(searchText);
    }
    
    private void ChangeSelectedMediaPanel(MediaPanel mediaPanel)
    {
        this.RaisePropertyChanged(nameof(ViewName));
        this.RaisePropertyChanged(nameof(SelectedMediaPanel));
    }
}