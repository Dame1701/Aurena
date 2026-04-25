// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive.Linq;
using System.Windows.Input;
using Audora.Core.Enums;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.UI;
using Avalonia.Threading;
using Microsoft.Extensions.Configuration;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Audora;

public class MediaPluginsHostViewModel : ReactiveObject
{
    private readonly IDispatcher _dispatcher;
    private readonly IMemoryMessageBus _messageBus;
    private readonly ObservableAsPropertyHelper<string> _selectedPluginFriendlyName;

    private readonly ObservableAsPropertyHelper<bool> _showMediaPanels;
    private readonly ObservableAsPropertyHelper<bool> _showSearch;
    private readonly ObservableAsPropertyHelper<bool> _showSearchResults;
    private readonly ObservableAsPropertyHelper<bool> _showTracks;
    private AppMode _appMode = AppMode.Player;
    private MediaBrowserViewType _selectedMediaBrowserView = MediaBrowserViewType.MediaPanels;

    private MediaPluginViewModel? _selectedMediaPlugin;

    public MediaPluginsHostViewModel(
        IConfiguration configuration,
        IMemoryMessageBus messageBus,
        IEnumerable<MediaPluginViewModel> mediaPlugins,
        ISearchResultsViewModel searchResultsViewModel,
        IDispatcher dispatcher)
    {
        _messageBus = messageBus;
        _dispatcher = dispatcher;
        SearchResultsViewModel = searchResultsViewModel;

        ClearSearchCommand = ReactiveCommand.Create(() => SearchText = string.Empty);

        _showMediaPanels = this.WhenAnyValue(x => x.SelectedMediaBrowserView)
            .Select(v => v == MediaBrowserViewType.MediaPanels)
            .ToProperty(this, x => x.ShowMediaPanels);

        _showTracks = this.WhenAnyValue(x => x.SelectedMediaBrowserView)
            .Select(v => v == MediaBrowserViewType.Tracks)
            .ToProperty(this, x => x.ShowTracks);

        _showSearchResults = this.WhenAnyValue(x => x.SelectedMediaBrowserView)
            .Select(v => v == MediaBrowserViewType.SearchResults)
            .ToProperty(this, x => x.ShowSearchResults);

        _selectedPluginFriendlyName = this.WhenAnyValue(x => x.SelectedMediaPlugin)
            .Select(p => p?.FriendlyName ?? string.Empty)
            .ToProperty(this, x => x.SelectedPluginFriendlyName);

        _showSearch = this.WhenAnyValue(x => x.SelectedMediaPlugin)
            .Select(p => p?.SupportsSearch == true)
            .ToProperty(this, x => x.ShowSearch);

        this.WhenAnyValue(x => x.SelectedMediaPlugin)
            .Subscribe(_ => this.RaisePropertyChanged(nameof(PluginDetailsViewModel)));

        AvailablePlugins = SetupPlugins(mediaPlugins.ToList(), configuration["PluginTabOrder"]);

        var lastPluginName = configuration["UI:LastSelectedPlugin"];
        var restoredPlugin = !string.IsNullOrEmpty(lastPluginName)
            ? AvailablePlugins.FirstOrDefault(p => p.PluginName == lastPluginName)
            : null;

        if (restoredPlugin is not null)
        {
            ChangeSelectedMediaPlugin(restoredPlugin);
        }
        else
        {
            SelectPlugin(AvailablePlugins.FirstOrDefault());
        }

        this.WhenAnyValue(x => x.SearchText)
            .Throttle(TimeSpan.FromMilliseconds(300))
            .DistinctUntilChanged()
            .ObserveOn(AvaloniaScheduler.Instance)
            .Subscribe(PerformSearch);

        messageBus.Subscribe<MediaBrowserViewChangedEvent>(AlbumViewChanged).BindToApplicationLifetime();
        messageBus.Subscribe<RequestPluginTabChangeEvent>(RequestPluginTabChange).BindToApplicationLifetime();
        messageBus.Subscribe<NavigateToPlayingCollectionEvent>(NavigateToPlayingCollection).BindToApplicationLifetime();
    }

    public MediaPluginViewModel? SelectedMediaPlugin
    {
        get => _selectedMediaPlugin;
        private set => this.RaiseAndSetIfChanged(ref _selectedMediaPlugin, value);
    }

    public MediaBrowserViewType SelectedMediaBrowserView
    {
        get => _selectedMediaBrowserView;
        private set => this.RaiseAndSetIfChanged(ref _selectedMediaBrowserView, value);
    }

    public ObservableCollection<MediaPluginViewModel> AvailablePlugins { get; init; }

    public ICommand ClearSearchCommand { get; }

    public ISearchResultsViewModel SearchResultsViewModel { get; }

    public string SearchText
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string SelectedPluginFriendlyName => _selectedPluginFriendlyName.Value;

    public IPluginDetailsViewModel? PluginDetailsViewModel => SelectedMediaPlugin?.DetailsViewModel;

    public bool ShowMediaPanels => _showMediaPanels.Value;
    public bool ShowTracks => _showTracks.Value;
    public bool ShowSearchResults => _showSearchResults.Value;
    public bool ShowSearch => _showSearch.Value;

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
        SelectedMediaBrowserView = MediaBrowserViewType.MediaPanels;
    }

    /// <summary>
    ///     Handles the transport bar "back to album/playlist" navigation atomically:
    ///     switches the plugin tab, sets the Tracks view, raises all dependent properties,
    ///     then notifies the detail VM to load the collection — all within the single
    ///     Task.Run that the message bus allocates for this event, so nothing can race.
    /// </summary>
    private void NavigateToPlayingCollection(NavigateToPlayingCollectionEvent e)
    {
        if (_appMode == AppMode.Jukebox)
        {
            return;
        }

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
        SelectedMediaBrowserView = MediaBrowserViewType.Tracks;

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
        SelectedMediaBrowserView =
            args.ViewType == MediaBrowserViewType.MediaPanels && !string.IsNullOrEmpty(SearchText)
                ? MediaBrowserViewType.SearchResults
                : args.ViewType;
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
            if (SelectedMediaBrowserView == MediaBrowserViewType.SearchResults)
            {
                SelectedMediaBrowserView = MediaBrowserViewType.MediaPanels;
            }
        }
        else
        {
            SelectedMediaBrowserView = MediaBrowserViewType.SearchResults;
        }

        SelectedMediaPlugin?.PerformSearch(searchText);
    }

    private void ChangeSelectedMediaPlugin(MediaPluginViewModel mediaPlugin)
    {
        if (!mediaPlugin.SupportsSearch && !string.IsNullOrEmpty(SearchText))
        {
            SearchText = string.Empty;
        }

        var wasJukebox = _appMode == AppMode.Jukebox;
        var isJukebox = mediaPlugin.TriggersJukeboxMode;

        SelectPlugin(mediaPlugin);

        if (isJukebox != wasJukebox)
        {
            _appMode = isJukebox ? AppMode.Jukebox : AppMode.Player;
            _messageBus.Publish(new AppModeChangedEvent(_appMode));
        }

        _messageBus.Publish(new SelectedPluginChangedEvent(mediaPlugin.PluginName));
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
            selectedPlugin.IsSelected = true;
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