using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Testing;
using Jukebox.Plugin.Jukebox;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Jukebox.Plugin.Tests;

// Pins the jukebox's next-track provider: the delegate it installs on the audio service carries the queued
// entry's own position, so a collection holding the same track id twice advances to the entry's real index
// rather than the first occurrence an id-search would find.
public sealed class JukeboxNextTrackTests
{
    private readonly IAudioPlayService _audio = Substitute.For<IAudioPlayService>();
    private readonly SyncBus _bus = new();
    private readonly IServiceScopeFactory _scopeFactory = Substitute.For<IServiceScopeFactory>();
    private readonly JukeboxSettings _settings = new()
    {
        CooldownEnabled = false
    };

    [Fact]
    public async Task InstalledProvider_PeeksQueuedEntryAtItsOwnIndex_ForDuplicateTrackId()
    {
        // Arrange — a collection with the same track id at positions 0 and 2.
        var collectionId = Guid.NewGuid();
        var dupId = TrackId.Generate();
        var tracks = new[]
        {
            SharedTestData.Track(index: 0, name: "A", id: dupId),
            SharedTestData.Track(index: 1, name: "B"),
            SharedTestData.Track(index: 2, name: "A", id: dupId)
        };
        var collection = new TrackCollection
        {
            CollectionId = collectionId,
            OrderedTracks = tracks.ToList()
        };

        var store = Substitute.For<ITrackStore>();
        store.GetHydratedItemAsync(collectionId).Returns(collection);
        store.GetItem(collectionId).Returns(collection);

        var service = new JukeboxService(
            _bus, _audio, [store], _scopeFactory, _settings, NullLogger<JukeboxService>.Instance);

        // First add activates the jukebox and pulls the head into now-playing — which installs the provider.
        await service.AddTrackAsync("A", "A", collectionId, 0, "A", null, null, null, null);
        // Second add queues the duplicate (index 2) at the front of the queue — the imminent next track.
        await service.AddTrackAsync("A", "A", collectionId, 2, "A", null, null, null, null);

        // Act — invoke the provider the jukebox installed on the audio service.
        var provider = _audio.NextTrackProvider;
        Assert.NotNull(provider);
        var selection = provider!();

        // Assert — it carries the queued entry's own index (2), pointing at the second occurrence.
        Assert.NotNull(selection);
        Assert.Equal(2, selection!.Value.Index);
        Assert.Same(tracks[2], selection.Value.Track);
    }
}
