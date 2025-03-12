// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Reactive.Linq;
using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using ReactiveUI;

namespace Audora.ViewModels;

public class MediaPanelsViewModel : ReactiveObject
{
    private IMediaPanelViewModel? _selectedMediaPanelViewModel;
    
    private MediaBrowserViewType _selectedMediaBrowserView = MediaBrowserViewType.MediaPanels;
    
    private MediaPanel _selectedMediaPanel;
    
    private string _searchText = string.Empty;

    public MediaPanel SelectedMediaPanel
    {
        get => _selectedMediaPanel;
        set
        {
            _selectedMediaPanel = value;
            ChangeSelectedMediaPanel(value);
        }
    }
    
    public ICommand ChangeMediaPanelCommand { get; }
    
    public MediaPanelsViewModel(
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
        
        ChangeMediaPanelCommand = ReactiveCommand.Create<MediaPanel>(ChangeSelectedMediaPanel);
        
        this.WhenAnyValue(x => x.SearchText)
            .Throttle(TimeSpan.FromMilliseconds(300))
            .DistinctUntilChanged()
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(PerformSearch);
        
        messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.MediaPanels));

        SelectedMediaPanel = MediaPanel.Albums;
    }
    
    public string SearchText
    {
        get => _searchText;
        set => this.RaiseAndSetIfChanged(ref _searchText, value);
    }
    
    public string? ViewName => _selectedMediaPanelViewModel?.ViewName;
    
    public AlbumPanelViewModel AlbumPanelViewModel { get; }
    
    public PlaylistPanelViewModel PlaylistPanelViewModel { get; }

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
        _selectedMediaPanelViewModel?.PerformSearch(searchText);
    }
    
    private void ChangeSelectedMediaPanel(MediaPanel mediaPanel)
    {
        switch (mediaPanel)
        {
            case MediaPanel.Albums:
                _selectedMediaPanelViewModel = AlbumPanelViewModel;
                break;
            case MediaPanel.Podcasts:
                break;
            case MediaPanel.Playlists:
                _selectedMediaPanelViewModel = PlaylistPanelViewModel;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(mediaPanel), mediaPanel, null);
        }
        
        this.RaisePropertyChanged(nameof(ViewName));
        this.RaisePropertyChanged(nameof(SelectedMediaPanel));
    }
}