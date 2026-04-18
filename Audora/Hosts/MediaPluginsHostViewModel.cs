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
using ReactiveUI.Avalonia;

namespace Audora;

public class MediaPluginsHostViewModel : ReactiveObject
{
    private readonly IMemoryMessageBus _messageBus;
    private MediaBrowserViewType _selectedMediaBrowserView = MediaBrowserViewType.MediaPanels;

    public MediaPluginsHostViewModel(
        IConfiguration configuration,
        IMemoryMessageBus messageBus,
        IEnumerable<MediaPluginViewModel> mediaPlugins,
        ISearchResultsViewModel searchResultsViewModel)
    {
        _messageBus = messageBus;
        SearchResultsViewModel = searchResultsViewModel;
        AvailablePlugins = SetupPlugins(mediaPlugins.ToList(), configuration["PluginTabOrder"]);
        SelectPlugin(AvailablePlugins.FirstOrDefault());

        ClearSearchCommand = ReactiveCommand.Create(() => SearchText = string.Empty);

        this.WhenAnyValue(x => x.SearchText)
            .Throttle(TimeSpan.FromMilliseconds(300))
            .DistinctUntilChanged()
            .ObserveOn(AvaloniaScheduler.Instance)
            .Subscribe(PerformSearch);

        _ = messageBus.Subscribe<MediaBrowserViewChangedEvent>(AlbumViewChanged);
        _ = messageBus.Subscribe<RequestPluginTabChangeEvent>(RequestPluginTabChange);
        _ = messageBus.Subscribe<NavigateToPlayingCollectionEvent>(NavigateToPlayingCollection);

        messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.MediaPanels));
    }

    public MediaPluginViewModel? SelectedMediaPlugin { get; private set; }

    public ObservableCollection<MediaPluginViewModel> AvailablePlugins { get; init; }

    public ICommand ClearSearchCommand { get; }

    public ISearchResultsViewModel SearchResultsViewModel { get; }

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

    public bool ShowSearchResults => _selectedMediaBrowserView == MediaBrowserViewType.SearchResults;

    public bool ShowSearch => SelectedMediaPlugin?.SupportsSearch == true;

    private void RequestPluginTabChange(RequestPluginTabChangeEvent args)
    {
        var plugin = AvailablePlugins.FirstOrDefault(p => p.PluginName == args.PluginName);
        if (plugin is null)
        {
            return;
        }

        if (!plugin.SupportsSearch && !string.IsNullOrEmpty(SearchText))
        {
            SearchText = string.Empty;
        }

        SelectPlugin(plugin);
        _selectedMediaBrowserView = MediaBrowserViewType.MediaPanels;
        RaiseViewPropertyChanges();
        this.RaisePropertyChanged(nameof(SelectedPluginFriendlyName));
        this.RaisePropertyChanged(nameof(SelectedMediaPlugin));
        this.RaisePropertyChanged(nameof(PluginDetailsViewModel));
        this.RaisePropertyChanged(nameof(ShowSearch));
    }

    /// <summary>
    ///     Handles the transport bar "back to album/playlist" navigation atomically:
    ///     switches the plugin tab, sets the Tracks view, raises all dependent properties,
    ///     then notifies the detail VM to load the collection — all within the single
    ///     Task.Run that the message bus allocates for this event, so nothing can race.
    /// </summary>
    private void NavigateToPlayingCollection(NavigateToPlayingCollectionEvent e)
    {
        var plugin = AvailablePlugins.FirstOrDefault(p => p.PluginName == e.PluginName);
        if (plugin is null)
        {
            return;
        }

        if (!plugin.SupportsSearch && !string.IsNullOrEmpty(SearchText))
        {
            SearchText = string.Empty;
        }

        SelectPlugin(plugin);
        _selectedMediaBrowserView = MediaBrowserViewType.Tracks;

        RaiseViewPropertyChanges();
        this.RaisePropertyChanged(nameof(SelectedPluginFriendlyName));
        this.RaisePropertyChanged(nameof(SelectedMediaPlugin));
        this.RaisePropertyChanged(nameof(PluginDetailsViewModel));
        this.RaisePropertyChanged(nameof(ShowSearch));

        // Tell the plugin's detail VM which collection to display. This is a separate
        // async dispatch but the view state (Tracks) is already committed above, so
        // nothing in this handler's publish chain can reset it back to MediaPanels.
        _messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(e.Collection));
    }

    private void AlbumViewChanged(MediaBrowserViewChangedEvent args)
    {
        // If returning to the media panels while a search is still active,
        // go back to search results instead (covers both: direct back from
        // search results, and back from a track opened via search results).
        if (args.ViewType == MediaBrowserViewType.MediaPanels && !string.IsNullOrEmpty(SearchText))
        {
            _selectedMediaBrowserView = MediaBrowserViewType.SearchResults;
        }
        else
        {
            _selectedMediaBrowserView = args.ViewType;
        }

        RaiseViewPropertyChanges();
    }

    private void PerformSearch(string searchText)
    {
        if (string.IsNullOrEmpty(searchText))
        {
            SearchResultsViewModel.Clear();
            // Only return to the media panels if we were in search results.
            // If the user navigated to a track list (e.g. via the transport
            // "back to album" button), leave the Tracks view in place — the
            // 300 ms throttle fires after the navigation is already complete.
            if (_selectedMediaBrowserView == MediaBrowserViewType.SearchResults)
            {
                _selectedMediaBrowserView = MediaBrowserViewType.MediaPanels;
            }
        }
        else
        {
            _selectedMediaBrowserView = MediaBrowserViewType.SearchResults;
        }

        RaiseViewPropertyChanges();
        SelectedMediaPlugin?.PerformSearch(searchText);
    }

    private void RaiseViewPropertyChanges()
    {
        this.RaisePropertyChanged(nameof(ShowMediaPanels));
        this.RaisePropertyChanged(nameof(ShowTracks));
        this.RaisePropertyChanged(nameof(ShowSearchResults));
    }

    private void ChangeSelectedMediaPlugin(MediaPluginViewModel mediaPlugin)
    {
        if (!mediaPlugin.SupportsSearch && !string.IsNullOrEmpty(SearchText))
        {
            SearchText = string.Empty;
        }

        SelectPlugin(mediaPlugin);

        this.RaisePropertyChanged(nameof(SelectedPluginFriendlyName));
        this.RaisePropertyChanged(nameof(SelectedMediaPlugin));
        this.RaisePropertyChanged(nameof(PluginDetailsViewModel));
        this.RaisePropertyChanged(nameof(ShowSearch));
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

        foreach (var plugin in sortedPlugins)
        {
            var captured = plugin;
            plugin.SelectCommand = ReactiveCommand.Create(() => ChangeSelectedMediaPlugin(captured));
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