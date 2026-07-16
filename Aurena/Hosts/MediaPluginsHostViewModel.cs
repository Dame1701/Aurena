// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive.Linq;
using System.Windows.Input;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Shell;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Avalonia.Threading;
using Microsoft.Extensions.Configuration;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Aurena;

public class MediaPluginsHostViewModel : ViewModelBase
{
    private readonly IMemoryMessageBus _messageBus;

    private readonly ObservableAsPropertyHelper<bool> _showMediaPanels;
    private readonly ObservableAsPropertyHelper<bool> _showSearch;
    private readonly ObservableAsPropertyHelper<bool> _showSearchResults;
    private readonly ObservableAsPropertyHelper<bool> _showTracks;
    private readonly IReadOnlyList<ITrackStore> _trackStores;
    private ShellMode? _currentShellMode; // null = standard player shell

    // A remote browse for a collection whose tab isn't open records that tab here, so selecting
    // it later opens straight into the Tracks view showing the now-playing collection.
    private MediaPluginViewModel? _pendingDetailViewPlugin;

    public MediaPluginsHostViewModel(
        IConfiguration configuration,
        IMemoryMessageBus messageBus,
        IEnumerable<MediaPluginViewModel> mediaPlugins,
        IEnumerable<ITrackStore> trackStores,
        IDispatcher dispatcher)
        : base(dispatcher)
    {
        _messageBus = messageBus;
        _trackStores = trackStores.ToList();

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

        messageBus.SubscribeAsync<MediaBrowserViewChangedEvent>(AlbumViewChanged);
        messageBus.SubscribeAsync<OpenCollectionEvent>(OpenCollection);
        messageBus.Subscribe<RequestPluginTabChangeEvent>(RequestPluginTabChange);
        messageBus.SubscribeAsync<NavigateToPlayingCollectionEvent>(NavigateToPlayingCollection);
        messageBus.Subscribe<SelectedPluginRequestedEvent>(_ => PublishSelectedPlugin());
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
    ///     Opens a collection in its detail (Tracks) view as one sequenced, race-free operation:
    ///     the collection is loaded into the owning plugin's detail view-model BEFORE the view is
    ///     switched, so the detail is never shown holding the previously-opened collection. The
    ///     in-app open path (grid click, search result) and the transport/remote paths all funnel
    ///     through here.
    /// </summary>
    private async Task OpenCollection(OpenCollectionEvent e)
    {
        // The event carries a frozen snapshot (an integration event never carries a live aggregate). The
        // owning plugin's detail ShowCollection and OwnsCollection both downcast to the native type, so
        // re-hydrate the native collection first — through the same track-store seam the transport path
        // uses — then resolve the plugin and open. Playlists has no track store, so this returns the
        // snapshot unchanged and its detail view-model consumes that directly.
        var collection = await ResolveNativeCollectionAsync(e.Collection);

        var plugin = e.PluginName is not null
            ? AvailablePlugins.FirstOrDefault(p => p.PluginName == e.PluginName)
            : AvailablePlugins.FirstOrDefault(p => p.OwnsCollection(collection)) ?? SelectedMediaPlugin;

        if (plugin is null)
        {
            return;
        }

        OnUi(() => OpenCollectionInDetail(plugin, collection, e.FocusTrackId));
    }

    // Shared navigation core. Must run on the UI thread (it mutates the detail's bound collections).
    // Loads the collection into the detail VM first, then switches the view, then publishes the
    // collection-changed notification for non-navigation observers (web/SSE relay, selected-album
    // tracking, and each detail VM's same-collection live-update path).
    private void OpenCollectionInDetail(MediaPluginViewModel plugin, TrackCollection collection, TrackId? focusTrackId)
    {
        SelectPlugin(plugin);

        if (plugin.DetailsViewModel is not null)
        {
            plugin.DetailsViewModel.ShowCollection(collection, focusTrackId);
            SelectedMediaBrowserView = MediaBrowserViewType.Tracks;
        }

        _messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(TrackCollectionSnapshot.From(collection), focusTrackId));
    }

    /// <summary>
    ///     Transport bar "back to album/playlist" navigation. Exits any active search, then opens
    ///     the playing collection through the shared, race-free navigation core.
    /// </summary>
    private async Task NavigateToPlayingCollection(NavigateToPlayingCollectionEvent e)
    {
        // A shell mode without a back button (e.g. jukebox) has no "back to playing collection" concept.
        if (_currentShellMode is { ShowBackButton: false })
        {
            return;
        }

        var plugin = AvailablePlugins.FirstOrDefault(p => p.PluginName == e.PluginName);
        if (plugin is null)
        {
            return;
        }

        // The transport hands us the frozen TrackCollectionSnapshot of the playing collection, but each
        // plugin's detail ShowCollection downcasts to its own native type and silently bails on anything
        // else — so opening the snapshot directly leaves an empty track view (visible only when the
        // collection wasn't already loaded in-app, e.g. it was started from the remote). Re-hydrate the
        // owning plugin's native collection (with its tracks) through the same track-store seam remote
        // browse/play uses, then open that.
        var collection = await ResolveNativeCollectionAsync(e.Collection);

        OnUi(() =>
        {
            if (!string.IsNullOrEmpty(SearchText))
            {
                SearchText = string.Empty;
            }

            OpenCollectionInDetail(plugin, collection, null);
        });
    }

    // Resolves a (possibly frozen) playing collection back to the owning plugin's native collection via
    // its ITrackStore. Falls back to the passed collection when no store owns the id (e.g. a source with
    // no track store yet), preserving the prior behaviour for those.
    private async Task<TrackCollection> ResolveNativeCollectionAsync(TrackCollection playing)
    {
        foreach (var store in _trackStores)
        {
            if (await store.GetHydratedItemAsync(playing.CollectionId) is { } native)
            {
                return native;
            }
        }

        return playing;
    }

    private async Task AlbumViewChanged(MediaBrowserViewChangedEvent args)
    {
        // A view-change carrying a collection comes from a remote-control browse. The event carries a
        // frozen snapshot (an integration event never carries a live aggregate), and OwnsCollection /
        // ShowCollection downcast to the native type — so re-hydrate the owning plugin's native
        // collection first, through the same track-store seam the open/transport paths use. Only navigate
        // the desktop into its Tracks view when the selected plugin owns that collection (the matching tab
        // is open) — otherwise leave the current view untouched, but remember the owning tab so selecting
        // it later opens straight into the now-playing track list.
        if (args.Collection is not null)
        {
            var collection = await ResolveNativeCollectionAsync(args.Collection);
            if (SelectedMediaPlugin?.OwnsCollection(collection) == true)
            {
                // Load + show inline (not via OpenCollectionInDetail): the remote publisher already
                // emitted the collection-changed broadcast, so re-publishing it here would double it.
                var plugin = SelectedMediaPlugin;
                OnUi(() =>
                {
                    plugin.DetailsViewModel?.ShowCollection(collection, null);
                    SelectedMediaBrowserView = MediaBrowserViewType.Tracks;
                });
            }
            else
            {
                _pendingDetailViewPlugin = AvailablePlugins.FirstOrDefault(p => p.OwnsCollection(collection));
            }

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

        var previousModeId = _currentShellMode?.Id;
        var newMode = mediaPlugin.ShellMode;

        SelectPlugin(mediaPlugin);

        if (newMode?.Id != previousModeId)
        {
            _currentShellMode = newMode;
            _messageBus.Publish(new ShellModeChangedEvent(newMode));
        }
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

    // Answers a SelectedPluginRequestedEvent: re-broadcasts the current tab so a late-constructed
    // subscriber (e.g. an editor restored after this host) can learn which tab is in front.
    private void PublishSelectedPlugin()
    {
        if (SelectedMediaPlugin is { } plugin)
        {
            _messageBus.Publish(new SelectedPluginChangedEvent(plugin.PluginName));
        }
    }

    private void SelectPlugin(MediaPluginViewModel? selectedPlugin)
    {
        var changed = !ReferenceEquals(SelectedMediaPlugin, selectedPlugin);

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

        // Announce a real change in the front tab from the single choke point all paths funnel through —
        // user tab clicks *and* programmatic switches (opening a collection in another tab, transport
        // "back to album", remote browse). Keeps tab trackers (last-tab persistence, the editors'
        // active-tab gate that drives auto-open) in sync, not just on manual clicks.
        if (changed && selectedPlugin is not null)
        {
            _messageBus.Publish(new SelectedPluginChangedEvent(selectedPlugin.PluginName));
        }
    }
}