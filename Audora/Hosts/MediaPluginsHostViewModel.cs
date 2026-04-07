// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive.Linq;
using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.UI;
using Microsoft.Extensions.Configuration;
using ReactiveUI;

namespace Audora;

public class MediaPluginsHostViewModel : ReactiveObject
{
    private MediaBrowserViewType _selectedMediaBrowserView = MediaBrowserViewType.MediaPanels;

    public MediaPluginsHostViewModel(
        IConfiguration configuration,
        IMemoryMessageBus messageBus,
        IEnumerable<MediaPluginViewModel> mediaPlugins)
    {
        AvailablePlugins = SetupPlugins(mediaPlugins.ToList(), configuration["PluginTabOrder"]);
        SelectPlugin(AvailablePlugins.FirstOrDefault());

        ChangeMediaPluginCommand = ReactiveCommand.Create<MediaPluginViewModel>(ChangeSelectedMediaPlugin);

        this.WhenAnyValue(x => x.SearchText)
            .Throttle(TimeSpan.FromMilliseconds(300))
            .DistinctUntilChanged()
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(PerformSearch);

        messageBus.Subscribe<MediaBrowserViewChangedEvent>(AlbumViewChanged);
        messageBus.Subscribe<RequestPluginTabChangeEvent>(RequestPluginTabChange);

        messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.MediaPanels));
    }

    public MediaPluginViewModel? SelectedMediaPlugin { get; private set; }

    public ObservableCollection<MediaPluginViewModel> AvailablePlugins { get; init; }

    public ICommand ChangeMediaPluginCommand { get; }

    public string SearchText
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string SelectedPluginFriendlyName =>
        SelectedMediaPlugin != null ? SelectedMediaPlugin.FriendlyName : string.Empty;

    public IPluginDetailsViewModel? PluginDetailsViewModel => SelectedMediaPlugin?.DetailsViewModel;

    public bool ShowMediaPanels => _selectedMediaBrowserView == MediaBrowserViewType.MediaPanels;

    public bool ShowTracks => _selectedMediaBrowserView == MediaBrowserViewType.Tracks;

    private void RequestPluginTabChange(RequestPluginTabChangeEvent args)
    {
        var plugin = AvailablePlugins.FirstOrDefault(p => p.PluginName == args.PluginName);
        if (plugin is null)
        {
            return;
        }

        SelectPlugin(plugin);
        _selectedMediaBrowserView = MediaBrowserViewType.MediaPanels;
        this.RaisePropertyChanged(nameof(ShowMediaPanels));
        this.RaisePropertyChanged(nameof(ShowTracks));
        this.RaisePropertyChanged(nameof(SelectedPluginFriendlyName));
        this.RaisePropertyChanged(nameof(SelectedMediaPlugin));
        this.RaisePropertyChanged(nameof(PluginDetailsViewModel));
    }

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

    private void ChangeSelectedMediaPlugin(MediaPluginViewModel mediaPlugin)
    {
        SelectPlugin(mediaPlugin);

        this.RaisePropertyChanged(nameof(SelectedPluginFriendlyName));
        this.RaisePropertyChanged(nameof(SelectedMediaPlugin));
        this.RaisePropertyChanged(nameof(PluginDetailsViewModel));
    }

    private ObservableCollection<MediaPluginViewModel> SetupPlugins(List<MediaPluginViewModel> plugins,
        string? pluginTabOrder)
    {
        var sortedPlugins = new ObservableCollection<MediaPluginViewModel>();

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

    private void SelectPlugin(MediaPluginViewModel? selectedPlugin)
    {
        SelectedMediaPlugin = selectedPlugin;

        if (selectedPlugin is not null)
        {
            if (SelectedMediaPlugin is not null)
            {
                SelectedMediaPlugin.IsSelected = true;
            }
        }

        foreach (var plugin in AvailablePlugins)
        {
            if (!plugin.Equals(selectedPlugin))
            {
                plugin.IsSelected = false;
            }
        }
    }
}