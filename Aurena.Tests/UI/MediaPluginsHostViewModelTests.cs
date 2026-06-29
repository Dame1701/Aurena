using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.Configuration;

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
        => new(
            new ConfigurationBuilder().Build(),
            bus,
            [plugin],
            [store],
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
        public override void PerformSearch(string searchTerms) { }
        protected override void ScanForMedia() { }
    }
}