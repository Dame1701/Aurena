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
using Microsoft.Extensions.Configuration;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Audora;

public class MediaPluginsHostViewModel : ReactiveObject
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly ObservableAsPropertyHelper<string> _selectedPluginFriendlyName;

    private readonly ObservableAsPropertyHelper<bool> _showMediaPanels;
    private readonly ObservableAsPropertyHelper<bool> _showSearch;
    private readonly ObservableAsPropertyHelper<bool> _showSearchResults;
    private readonly ObservableAsPropertyHelper<bool> _showTracks;
    private AppMode _appMode = AppMode.Player;

    // A remote browse for a collection whose tab isn't open records that tab here, so selecting
    // it later opens straight into the Tracks view showing the now-playing collection.
    private MediaPluginViewModel? _pendingDetailViewPlugin;

    public MediaPluginsHostViewModel(
        IConfiguration configuration,
        IMemoryMessageBus messageBus,
        IEnumerable<MediaPluginViewModel> mediaPlugins)
    {
        _messageBus = messageBus;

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

        _showSearch = this.WhenAnyValue(x => x.SelectedMediaPlugin)
            .Select(p => p?.SupportsSearch == true)
            .ToProperty(this, x => x.ShowSearch);

        this.WhenAnyValue(x => x.SelectedMediaPlugin)
            .Subscribe(_ =>
            {
                this.RaisePropertyChanged(nameof(PluginDetailsViewModel));
                this.RaisePropertyChanged(nameof(SearchResultsViewModel));
            });

        AvailablePlugins = SetupPlugins(mediaPlugins.ToList(), configuration["Shell:PluginTabOrder"]);

        var lastPluginName = configuration["Shell:LastSelectedPluginTab"];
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
            .Skip(1)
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
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public MediaBrowserViewType SelectedMediaBrowserView
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = MediaBrowserViewType.MediaPanels;

    public ObservableCollection<MediaPluginViewModel> AvailablePlugins { get; init; }

    public ICommand ClearSearchCommand { get; }

    public ISearchResultsViewModel? SearchResultsViewModel => SelectedMediaPlugin?.SearchResultsViewModel;

    public string SearchText
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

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

        if (!string.IsNullOrEmpty(SearchText))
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

        if (!string.IsNullOrEmpty(SearchText))
        {
            SearchText = string.Empty;
        }

        SelectPlugin(plugin);

        // Only enter Tracks view when the plugin provides a DetailsViewModel.
        // Plugins that manage their own navigation (e.g. Retro) stay in MediaPanels
        // and handle the collection event themselves to avoid visual-parent conflicts
        // that arise when both ContentControls resolve to the same VM instance.
        if (plugin.DetailsViewModel != null)
        {
            SelectedMediaBrowserView = MediaBrowserViewType.Tracks;
        }

        _messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(e.Collection));
    }

    private void AlbumViewChanged(MediaBrowserViewChangedEvent args)
    {
        // A view-change carrying a collection comes from a remote-control browse. Only navigate
        // the desktop into its Tracks view when the selected plugin owns that collection (the
        // matching tab is open). Otherwise leave the current view untouched, but remember the
        // owning tab so selecting it later opens straight into the now-playing track list. The
        // collection itself already updates under the covers, so the playing track is highlighted.
        if (args.Collection is not null && SelectedMediaPlugin?.OwnsCollection(args.Collection) != true)
        {
            _pendingDetailViewPlugin = AvailablePlugins.FirstOrDefault(p => p.OwnsCollection(args.Collection));
            return;
        }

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
            SelectedMediaPlugin?.SearchResultsViewModel?.Clear();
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
        // Each plugin's search is independent: switching tabs abandons any active search and
        // returns to the new plugin's panels, rather than carrying the query or a stale results pane.
        if (!string.IsNullOrEmpty(SearchText))
        {
            SearchText = string.Empty;
            if (SelectedMediaBrowserView == MediaBrowserViewType.SearchResults)
            {
                SelectedMediaBrowserView = MediaBrowserViewType.MediaPanels;
            }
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

        // Consume a remote browse that flipped this tab's track list under the covers: open it in
        // the Tracks view so the now-playing collection is shown with its playing track selected.
        if (selectedPlugin is not null && selectedPlugin == _pendingDetailViewPlugin)
        {
            SelectedMediaBrowserView = MediaBrowserViewType.Tracks;
            _pendingDetailViewPlugin = null;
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