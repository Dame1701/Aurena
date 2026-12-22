// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.UI;

// The media host's transport "back to playing collection" navigation. The transport hands it the frozen
// TrackCollectionSnapshot of the playing collection, but each plugin's detail ShowCollection downcasts to
// its own native collection type and bails on anything else — so the host must re-hydrate the native
// collection (with its tracks) via the owning plugin's ITrackStore before opening it. Without that, a
// collection started from the remote (never loaded in-app) opens an empty track view.
public sealed class MediaPluginsHostViewModelTests
{
    private static MediaPluginsHostViewModel CreateHost(
        MediaPluginViewModel plugin, ITrackStore store, SyncBus bus)
        => CreateHost([plugin], store, bus);

    private static MediaPluginsHostViewModel CreateHost(
        MediaPluginViewModel[] plugins, ITrackStore store, SyncBus bus)
        => new(
            new ConfigurationBuilder().Build(),
            bus,
            plugins,
            [store],
            new GlobalSearchViewModel(
                [], [store], [], bus, new ConfigurationBuilder().Build(), new ImmediateDispatcher(),
                NullLogger<GlobalSearchViewModel>.Instance),
            new ImmediateDispatcher());

    [Fact]
    public void NavigateToPlayingCollection_OpensTheNativeCollection_NotThePlayingSnapshot()
    {
        // Arrange — a plugin whose detail VM captures what it is asked to show, and a track store that
        // hydrates the playing id back to a distinct native collection instance.
        var bus = new SyncBus();
        var collectionId = Guid.NewGuid();
        var native = new FakeCollection
        {
            CollectionId = collectionId,
            Name = "Native"
        };
        var snapshot = TrackCollectionSnapshot.From(
            new FakeCollection
            {
                CollectionId = collectionId,
                Name = "Playing snapshot"
            });
        var details = new CapturingDetails();
        var plugin = new FakePlugin("Retro", details);
        var host = CreateHost(plugin, new FakeStore(native), bus);

        // Act — the transport publishes the frozen playing collection.
        bus.Publish(new NavigateToPlayingCollectionEvent("Retro", snapshot));

        // Assert — the detail VM received the re-hydrated native collection, not the snapshot (which it
        // would have silently rejected, leaving the track view empty).
        Assert.Same(native, details.Shown);
    }

    [Fact]
    public void NavigateToPlayingCollection_FallsBackToTheGivenCollection_WhenNoStoreOwnsIt()
    {
        // Arrange — a store that owns nothing (e.g. a source with no track store yet). The host must
        // still open the collection it was handed rather than dropping the navigation.
        var bus = new SyncBus();
        var snapshot = TrackCollectionSnapshot.From(
            new FakeCollection
            {
                CollectionId = Guid.NewGuid(),
                Name = "Playing snapshot"
            });
        var details = new CapturingDetails();
        var plugin = new FakePlugin("Playlists", details);
        var host = CreateHost(plugin, new FakeStore(null), bus);

        // Act
        bus.Publish(new NavigateToPlayingCollectionEvent("Playlists", snapshot));

        // Assert — unchanged prior behaviour: the passed collection is opened.
        Assert.Same(snapshot, details.Shown);
    }

    [Fact]
    public void ANonBlankGlobalSearchQuery_SwitchesToTheGlobalSearchView()
    {
        // Arrange
        var bus = new SyncBus();
        var host = CreateHost(new FakePlugin("Albums", new CapturingDetails()), new FakeStore(null), bus);

        // Act
        host.GlobalSearch.Query = "dark side";

        // Assert
        Assert.Equal(MediaBrowserViewType.GlobalSearch, host.SelectedMediaBrowserView);
    }

    [Fact]
    public void NavigatingBackToThePanels_ReturnsToTheSearchList_WhileTheQueryIsStillSet()
    {
        // Arrange — a global search is active and a result has been opened (Tracks view). The query box
        // still holds the search text.
        var bus = new SyncBus();
        var host = CreateHost(new FakePlugin("Albums", new CapturingDetails()), new FakeStore(null), bus);
        host.GlobalSearch.Query = "dark side";

        // Act — the detail view's back button asks to return to the panels.
        bus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.MediaPanels));

        // Assert — the search list reappears rather than the main tabs, because the query is still set.
        // The main tabs must not return until the search box is emptied.
        Assert.Equal(MediaBrowserViewType.GlobalSearch, host.SelectedMediaBrowserView);
    }

    [Fact]
    public void ClearingTheGlobalSearchQuery_ReturnsToThePanels()
    {
        // Arrange — a global search is active.
        var bus = new SyncBus();
        var host = CreateHost(new FakePlugin("Albums", new CapturingDetails()), new FakeStore(null), bus);
        host.GlobalSearch.Query = "dark side";

        // Act
        host.GlobalSearch.Query = string.Empty;

        // Assert
        Assert.Equal(MediaBrowserViewType.MediaPanels, host.SelectedMediaBrowserView);
    }

    [Fact]
    public async Task OpenCollection_RoutesToTheOwningPlugin_NotTheSelectedTab()
    {
        // Arrange — the front tab owns nothing; a second, unselected tab owns the collection. This is the
        // global-search case: a result is opened while some other tab is selected. Only when the owning
        // plugin declares ownership (OwnsCollection) can the host route there instead of the selected tab.
        var bus = new SyncBus();
        var collectionId = Guid.NewGuid();
        var owned = new FakeCollection
        {
            CollectionId = collectionId,
            Name = "Owned"
        };
        var selectedDetails = new CapturingDetails();
        var ownerDetails = new CapturingDetails();
        var selected = new FakePlugin("Albums", selectedDetails);
        var owner = new OwningFakePlugin("Retro", ownerDetails);
        var host = CreateHost([selected, owner], new FakeStore(owned), bus);

        // Act — open the collection the way a global-search result click does (no plugin name given).
        bus.PublishOpenCollection(owned);
        await Task.Yield();

        // Assert — the owning (unselected) tab received it; the selected tab did not.
        Assert.Same(owned, ownerDetails.Shown);
        Assert.Null(selectedDetails.Shown);
    }

    private sealed class FakeCollection : TrackCollection
    {
        public override string SourcePluginName => "Retro";
    }

    private sealed class CapturingDetails : IPluginDetailsViewModel
    {
        public TrackCollection? Shown { get; private set; }

        public void ShowCollection(TrackCollection collection, TrackId? focusTrackId) => Shown = collection;
    }

    private sealed class FakeStore(TrackCollection? native) : ITrackStore
    {
        public TrackCollection? GetItem(Guid id) => null;

        public Task<TrackCollection?> GetHydratedItemAsync(Guid id)
            => Task.FromResult(native is not null && native.CollectionId == id ? native : null);
    }

    private sealed class FakePlugin(string pluginName, IPluginDetailsViewModel details) : MediaPluginViewModel
    {
        public override IconDescriptor Icon => PackIconPhosphorIconsKind.File;
        public override string FriendlyName => pluginName;
        public override string PluginName => pluginName;
        public override IPluginDetailsViewModel? DetailsViewModel => details;
        protected override void ScanForMedia() { }
    }

    // A plugin that declares ownership of FakeCollection — the analog of Album/Retro/Podcast recognising
    // their own collection type, which is what lets the host route an open to the owning tab.
    private sealed class OwningFakePlugin(string pluginName, IPluginDetailsViewModel details)
        : MediaPluginViewModel
    {
        public override IconDescriptor Icon => PackIconPhosphorIconsKind.File;
        public override string FriendlyName => pluginName;
        public override string PluginName => pluginName;
        public override IPluginDetailsViewModel? DetailsViewModel => details;
        public override bool OwnsCollection(TrackCollection collection) => collection is FakeCollection;
        protected override void ScanForMedia() { }
    }
}