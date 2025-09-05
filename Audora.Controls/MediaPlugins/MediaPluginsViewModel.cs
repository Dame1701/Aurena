// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive.Linq;
using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Avalonia.Controls;
using ReactiveUI;

namespace Audora.Controls.MediaPlugins;

public class MediaPluginsViewModel : ReactiveObject
{
    private IMediaPluginViewModel? _selectedMediaPlugin;
    
    private MediaBrowserViewType _selectedMediaBrowserView = MediaBrowserViewType.MediaPanels;
    
    private string _searchText = string.Empty;
    
    public ObservableCollection<IMediaPluginViewModel> AvailablePlugins { get; init; }
    
    public IMediaPluginViewModel? SelectedMediaPlugin
    {
        get => _selectedMediaPlugin;
        set
        {
            _selectedMediaPlugin = value;
            
            this.RaisePropertyChanged(nameof(SelectedMediaPluginViewName));
            this.RaisePropertyChanged(nameof(SelectedMediaPluginView));
        }
    }
    
    public ICommand ChangeMediaPluginCommand { get; }
    
    public MediaPluginsViewModel(
        IMemoryMessageBus messageBus,
        IEnumerable<IMediaPluginViewModel> mediaPlugins,
        TrackListViewModel trackListViewModel)
    {
        messageBus.Subscribe<MediaBrowserViewChangedEvent>(AlbumViewChanged);

        AvailablePlugins = new ObservableCollection<IMediaPluginViewModel>(mediaPlugins);
        if (AvailablePlugins.Count > 0)
        {
            SelectedMediaPlugin = AvailablePlugins[2];
        }

        //SelectedMediaPlugin = MediaPlugin.Album;
        
        TrackListViewModel = trackListViewModel;
        
        
        ChangeMediaPluginCommand = ReactiveCommand.Create<IMediaPluginViewModel>(ChangeSelectedMediaPlugin);
        
        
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
    
    public string SelectedMediaPluginViewName => SelectedMediaPlugin !=null ? SelectedMediaPlugin.ViewName : string.Empty;

    public UserControl SelectedMediaPluginView => SelectedMediaPlugin !=null ? SelectedMediaPlugin.View : new UserControl();
    
    public TrackListViewModel TrackListViewModel { get; }
    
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
        SelectedMediaPlugin?.PerformSearch(searchText);
    }
    
    private void ChangeSelectedMediaPlugin(IMediaPluginViewModel mediaPlugin)
    {
        SelectedMediaPlugin = mediaPlugin;
    }
}