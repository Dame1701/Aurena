// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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

namespace Aurena;

public class MediaPluginsHostViewModel : ViewModelBase
{
    // The tab-order string is a plain comma-separated list of plugin names. A lone '|' entry isn't a plugin —
    // it's a divider marker that opens a new cluster at the next plugin (see ParseClusterStarts). Mirrors the
    // editor strip's grouping, laid out horizontally here so the divider is a vertical line.
    private const string ClusterDivider = "|";
    private const StringSplitOptions TabOrderSplitOptions = StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries;

    private readonly IMemoryMessageBus _messageBus;

    private readonly ObservableAsPropertyHelper<bool> _showGlobalSearch;
    private readonly ObservableAsPropertyHelper<bool> _showMediaPanels;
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
        GlobalSearchViewModel globalSearch,
        IDispatcher dispatcher)
        : base(dispatcher)
    {
        _messageBus = messageBus;
        _trackStores = trackStores.ToList();
        GlobalSearch = globalSearch;

        ClearSearchCommand = ReactiveCommand.Create(() => GlobalSearch.Query = string.Empty);

        _showMediaPanels = this.WhenAnyValue(x => x.SelectedMediaBrowserView)
            .Select(v => v == MediaBrowserViewType.MediaPanels)
            .ToProperty(this, x => x.ShowMediaPanels);

        _showTracks = this.WhenAnyValue(x => x.SelectedMediaBrowserView)
            .Select(v => v == MediaBrowserViewType.Tracks)
            .ToProperty(this, x => x.ShowTracks);

        _showGlobalSearch = this.WhenAnyValue(x => x.SelectedMediaBrowserView)
            .Select(v => v == MediaBrowserViewType.GlobalSearch)
            .ToProperty(this, x => x.ShowGlobalSearch);

        // The global-search box drives its own mode above the tabs: a non-blank query shows the merged
        // results view; clearing it returns to the panels. The query persists across tab switches (nothing
        // in the tab-change paths touches it), so search is genuinely global rather than per-tab.
        GlobalSearch.WhenAnyValue(x => x.Query)
            .Subscribe(query =>
            {
                if (!string.IsNullOrWhiteSpace(query))
                {
                    SelectedMediaBrowserView = MediaBrowserViewType.GlobalSearch;
                }
                else if (SelectedMediaBrowserView == MediaBrowserViewType.GlobalSearch)
                {
                    SelectedMediaBrowserView = MediaBrowserViewType.MediaPanels;
                }
            });

        this.WhenAnyValue(x => x.SelectedMediaPlugin)
            .Subscribe(_ => this.RaisePropertyChanged(nameof(PluginDetailsViewModel)));

        var pluginTabOrder = configuration["Shell:PluginTabOrder"];
        AvailablePlugins = SetupPlugins(mediaPlugins.ToList(), pluginTabOrder);

        // The strip is laid out in clusters. The tab-order string carries a '|' divider marker between
        // clusters, and the vertical divider lines are drawn from those markers — so the whole strip layout
        // (order *and* grouping) lives in one place (appsettings), not split across code.
        PluginGroups = BuildPluginClusters(AvailablePlugins, ParseClusterStarts(pluginTabOrder));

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

    // The plugin tabs split into clusters at the '|' divider markers in the tab-order string; a vertical
    // divider is drawn before every cluster but the first.
    public IReadOnlyList<PluginGroupViewModel> PluginGroups { get; }

    public ICommand ClearSearchCommand { get; }

    public GlobalSearchViewModel GlobalSearch { get; }

    public IPluginDetailsViewModel? PluginDetailsViewModel => SelectedMediaPlugin?.DetailsViewModel;

    public bool ShowMediaPanels => _showMediaPanels.Value;
    public bool ShowTracks => _showTracks.Value;
    public bool ShowGlobalSearch => _showGlobalSearch.Value;

    private void RequestPluginTabChange(RequestPluginTabChangeEvent args)
    {
        var plugin = AvailablePlugins.FirstOrDefault(p => p.PluginName == args.PluginName);
        if (plugin is null)
        {
            return;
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

        _messageBus.PublishLatest(new MediaBrowserTrackCollectionChangedEvent(TrackCollectionSnapshot.From(collection), focusTrackId));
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

        OnUi(() => OpenCollectionInDetail(plugin, collection, null));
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

        // A back-to-panels navigation (detail view's back button) must not reveal the tabs while a search
        // is still active — the search box owns the space above the tabs, so return to the results list and
        // leave the tabs hidden until the query is cleared.
        if (args.ViewType == MediaBrowserViewType.MediaPanels && !string.IsNullOrWhiteSpace(GlobalSearch.Query))
        {
            SelectedMediaBrowserView = MediaBrowserViewType.GlobalSearch;
            return;
        }

        SelectedMediaBrowserView = args.ViewType;
    }

    private void ChangeSelectedMediaPlugin(MediaPluginViewModel mediaPlugin)
    {
        var previousModeId = _currentShellMode?.Id;
        var newMode = mediaPlugin.ShellMode;

        SelectPlugin(mediaPlugin);

        if (newMode?.Id != previousModeId)
        {
            _currentShellMode = newMode;
            _messageBus.Publish(new ShellModeChangedEvent(newMode));
        }
    }

    private ObservableCollection<MediaPluginViewModel> SetupPlugins(List<MediaPluginViewModel> plugins, string? pluginTabOrder)
    {
        var sortedPlugins = new ObservableCollection<MediaPluginViewModel>();
        if (pluginTabOrder is not null)
        {
            // A '|' entry is a divider marker, not a plugin name (handled by ParseClusterStarts), so it simply
            // matches no plugin here and is skipped along with any unknown name.
            foreach (var pluginName in pluginTabOrder.Split(',', TabOrderSplitOptions))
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

    // The names that begin a new cluster: the plugin immediately following each '|' divider marker in the
    // tab-order string. A trailing/duplicated marker with no plugin after it just adds nothing.
    private static HashSet<string> ParseClusterStarts(string? pluginTabOrder)
    {
        var starts = new HashSet<string>(StringComparer.Ordinal);
        if (pluginTabOrder is null)
        {
            return starts;
        }

        var afterDivider = false;
        foreach (var token in pluginTabOrder.Split(',', TabOrderSplitOptions))
        {
            if (token == ClusterDivider)
            {
                afterDivider = true;
            }
            else if (afterDivider)
            {
                starts.Add(token);
                afterDivider = false;
            }
        }

        return starts;
    }

    // Walk the ordered plugins, opening a fresh cluster at the very first one and at every plugin the
    // tab-order string marked as a cluster start. Plugins not named in the string (appended in registration
    // order) join the current cluster. A divider is drawn before every cluster but the first.
    private static IReadOnlyList<PluginGroupViewModel> BuildPluginClusters(
        IEnumerable<MediaPluginViewModel> plugins, HashSet<string> clusterStarts)
    {
        var clusters = new List<List<MediaPluginViewModel>>();
        foreach (var plugin in plugins)
        {
            if (clusters.Count == 0 || clusterStarts.Contains(plugin.PluginName))
            {
                clusters.Add([]);
            }

            clusters[^1].Add(plugin);
        }

        return clusters
            .Select((cluster, index) => new PluginGroupViewModel(cluster, index > 0))
            .ToArray();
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
        selectedPlugin?.IsSelected = true;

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