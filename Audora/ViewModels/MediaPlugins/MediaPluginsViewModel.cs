// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Reactive.Linq;
using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Avalonia.Controls;
using ReactiveUI;

namespace Audora.ViewModels;

public class MediaPluginsViewModel : ReactiveObject
{
    private readonly Dictionary<MediaPlugin, IMediaPluginViewModel> _availableMediaPlugins = new();
    private MediaPlugin _selectedMediaPlugin;
    
    private MediaBrowserViewType _selectedMediaBrowserView = MediaBrowserViewType.MediaPanels;
    
    private string _searchText = string.Empty;
    
    public MediaPlugin SelectedMediaPlugin
    {
        get => _selectedMediaPlugin;
        set
        {
            _selectedMediaPlugin = value;
            
            this.RaisePropertyChanged(nameof(ViewName));
            this.RaisePropertyChanged(nameof(View));
        }
    }
    
    public ICommand ChangeMediaPanelCommand { get; }
    
    public MediaPluginsViewModel(
        IMemoryMessageBus messageBus,
        IEnumerable<IMediaPluginViewModel> mediaPanels,
        TrackListViewModel trackListViewModel,
        PlaylistLibraryManagerViewModel playlistLibraryManagerViewModel)
    {
        messageBus.Subscribe<MediaBrowserViewChangedEvent>(AlbumViewChanged);

        foreach (var mediaPanel in mediaPanels)
        {
            _availableMediaPlugins.Add(mediaPanel.MediaPluginType, mediaPanel);
        }
        
        SelectedMediaPlugin = MediaPlugin.Album;
        
        TrackListViewModel = trackListViewModel;
        PlaylistLibraryManagerViewModel = playlistLibraryManagerViewModel;
        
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
    
    public string ViewName => _availableMediaPlugins[SelectedMediaPlugin].ViewName;
    
    public UserControl View => _availableMediaPlugins[SelectedMediaPlugin].View;
    
    public TrackListViewModel TrackListViewModel { get; }

    public PlaylistLibraryManagerViewModel PlaylistLibraryManagerViewModel { get; }
    
    public bool ShowMediaPanels => _selectedMediaBrowserView == MediaBrowserViewType.MediaPanels;
    
    public bool ShowTracks => _selectedMediaBrowserView == MediaBrowserViewType.Tracks;

    private void AlbumViewChanged(MediaBrowserViewChangedEvent args)
    {
        _selectedMediaBrowserView = args.ViewType;
        
        this.RaisePropertyChanged(nameof(ShowMediaPanels));
        this.RaisePropertyChanged(nameof(ShowTracks));
    }

    private void PerformSearch(string searchText)
    {
        _availableMediaPlugins[SelectedMediaPlugin].PerformSearch(searchText);
    }
    
    private void ChangeSelectedMediaPanel(MediaPlugin mediaPlugin)
    {
        SelectedMediaPlugin = mediaPlugin;
    }
}