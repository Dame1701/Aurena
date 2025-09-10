// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive.Linq;
using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Avalonia.Controls;
using Microsoft.Extensions.Configuration;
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
            SelectCurrentPlugin();

            this.RaisePropertyChanged();
            this.RaisePropertyChanged(nameof(SelectedPluginFriendlyName));
            this.RaisePropertyChanged(nameof(SelectedMediaPluginView));
        }
    }
    
    public ICommand ChangeMediaPluginCommand { get; }
    
    public MediaPluginsViewModel(
        IConfiguration configuration,
        IMemoryMessageBus messageBus,
        IEnumerable<IMediaPluginViewModel> mediaPlugins,
        TrackListViewModel trackListViewModel)
    {
        AvailablePlugins = SetupPlugins(mediaPlugins.ToList(), configuration["PluginTabOrder"]);
        SelectedMediaPlugin = AvailablePlugins.FirstOrDefault();

        TrackListViewModel = trackListViewModel;
        
        ChangeMediaPluginCommand = ReactiveCommand.Create<IMediaPluginViewModel>(ChangeSelectedMediaPlugin);
        
        this.WhenAnyValue(x => x.SearchText)
            .Throttle(TimeSpan.FromMilliseconds(300))
            .DistinctUntilChanged()
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(PerformSearch);

        messageBus.Subscribe<MediaBrowserViewChangedEvent>(AlbumViewChanged);
        
        messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.MediaPanels));
    }
    
    public string SearchText
    {
        get => _searchText;
        set => this.RaiseAndSetIfChanged(ref _searchText, value);
    }
    
    public string SelectedPluginFriendlyName => SelectedMediaPlugin !=null ? SelectedMediaPlugin.FriendlyName : string.Empty;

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

    private ObservableCollection<IMediaPluginViewModel> SetupPlugins(List<IMediaPluginViewModel> plugins, string? pluginTabOrder)
    {
        var sortedPlugins = new ObservableCollection<IMediaPluginViewModel>();
        
        if (pluginTabOrder is not null)
        {
            foreach (var pluginName in pluginTabOrder.Split(','))
            {
                var pluginToAdd = plugins.FirstOrDefault(mp => mp.PluginName == pluginName);
                if (pluginToAdd is null)
                {
                    continue;
                }

                sortedPlugins.Add(pluginToAdd);
                plugins.Remove(pluginToAdd);
            }
        }

        foreach (var plugin in plugins)
        {
            sortedPlugins.Add(plugin);
        }

        return sortedPlugins;
    }

    private void SelectCurrentPlugin()
    {
        foreach (var plugin in AvailablePlugins)
        {
            plugin.IsSelected = false;
        }
        
        if (_selectedMediaPlugin is not null)
        {
            _selectedMediaPlugin.IsSelected = true;
        }
    }
}