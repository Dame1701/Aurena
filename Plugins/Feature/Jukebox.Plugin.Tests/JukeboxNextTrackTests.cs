// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.Playback;
using Aurena.Core.TypedIds;
using Aurena.Testing;
using Jukebox.Plugin.Jukebox;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Jukebox.Plugin.Tests;

// Pins the jukebox's next-track navigator: the navigator it installs on the audio service carries the queued
// entry's own position AND its (frozen) collection, so a collection holding the same track id twice advances
// to the entry's real index rather than the first occurrence an id-search would find, and a cross-album jump
// switches to the entry's own collection gaplessly.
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
    public async Task InstalledNavigator_PeeksQueuedEntryAtItsOwnIndex_ForDuplicateTrackId()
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

        // Capture the navigator the jukebox installs as its override on the audio service.
        ITrackNavigator? installed = null;
        _audio.When(a => a.SetNavigatorOverride(Arg.Any<ITrackNavigator>()))
            .Do(ci => installed = ci.Arg<ITrackNavigator>());

        var service = new JukeboxService(
            _bus, _audio, [store], _scopeFactory, _settings, NullLogger<JukeboxService>.Instance);

        // First add activates the jukebox and pulls the head into now-playing — which installs the navigator.
        await service.AddTrackAsync("A", "A", collectionId, 0, "A", null, null, null, null);
        // Second add queues the duplicate (index 2) at the front of the queue — the imminent next track.
        await service.AddTrackAsync("A", "A", collectionId, 2, "A", null, null, null, null);

        // Act — peek through the navigator the jukebox installed (it ignores the cursor, using its own queue).
        Assert.NotNull(installed);
        var selection = installed!.PeekNext(default);

        // Assert — it carries the queued entry's own index (2), pointing at the second occurrence, plus the
        // collection that index addresses (frozen to a snapshot), and the track is that collection's element
        // at index 2 rather than the first occurrence.
        Assert.NotNull(selection);
        Assert.Equal(2, selection!.Value.Index);
        Assert.Equal(dupId, selection.Value.Track.Id);
        Assert.NotNull(selection.Value.Collection);
        Assert.Equal(collectionId, selection.Value.Collection!.CollectionId);
        Assert.Same(selection.Value.Collection.OrderedTracks[2], selection.Value.Track);
    }
}