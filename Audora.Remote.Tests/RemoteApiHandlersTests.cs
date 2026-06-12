using Audora.Core;
using Audora.Core.Events;
using Audora.Core.Models;
using Audora.Core.Remote;
using Audora.Core.Remote.Dtos;
using Audora.Core.Services;
using Audora.Core.TypedIds;
using Audora.Remote;
using Audora.Remote.Dtos;
using Audora.Testing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using NSubstitute;

namespace Audora.Remote.Tests;

// Behavioural coverage of the extracted Remote API handlers: each is called directly with substituted
// dependencies and the returned typed result (status + value) plus any published bus events are
// asserted — no Kestrel. TypedResults expose .Value/.StatusCode so the response can be inspected.
public sealed class RemoteApiHandlersTests
{
    private readonly IAudioPlayService _audio = Substitute.For<IAudioPlayService>();
    private readonly SyncBus _bus = new();

    // ── Playback state / collection ──────────────────────────────────────────────

    [Fact]
    public void GetPlaybackState_BuildsDtoFromAudioService()
    {
        // Arrange
        var collection = FakeCollection.With("Rumours", "Fleetwood Mac");
        var track = new FakeTrack { Name = "The Chain", Duration = TimeSpan.FromSeconds(270) };
        _audio.PlayingTrackCollection.Returns(collection);
        _audio.PlayingTrackIndex.Returns(3);
        _audio.State.Returns(PlayerState.Playing);
        _audio.Position.Returns(42f);
        _audio.GetTrackFromIndex(3).Returns(track);

        // Act
        var result = RemoteApiHandlers.GetPlaybackState(_audio);

        // Assert
        var dto = Assert.IsType<Ok<PlaybackStateDto>>(result).Value!;
        Assert.Equal("Playing", dto.State);
        Assert.Equal(3, dto.TrackIndex);
        Assert.Equal("The Chain", dto.TrackName);
        Assert.Equal("Rumours", dto.CollectionName);
        Assert.Equal("Fleetwood Mac", dto.Artist);
        Assert.Equal(42f, dto.Position);
        Assert.Equal(270, dto.DurationSeconds);
    }

    [Fact]
    public void GetPlaybackCollection_NoCollection_ReturnsNoContent()
    {
        // Arrange
        _audio.PlayingTrackCollection.Returns((TrackCollection?)null);

        // Act / Assert
        Assert.IsType<NoContent>(RemoteApiHandlers.GetPlaybackCollection(_audio));
    }

    [Fact]
    public void GetPlaybackCollection_MapsCollectionWithArtworkUrl()
    {
        // Arrange
        var collection = FakeCollection.With("Album", tracks: new FakeTrack { Name = "T1" });
        _audio.PlayingTrackCollection.Returns(collection);

        // Act
        var dto = Assert.IsType<Ok<TrackCollectionDto>>(RemoteApiHandlers.GetPlaybackCollection(_audio)).Value!;

        // Assert
        Assert.Equal($"/api/artwork/{collection.CollectionId}", dto.ArtworkUrl);
        Assert.Equal("T1", dto.Tracks.Single().Name);
    }

    // ── Transport commands ───────────────────────────────────────────────────────

    [Fact]
    public void Seek_ClampsPositionToValidRange()
    {
        // Act — an out-of-range seek is clamped to 0..100.
        RemoteApiHandlers.Seek(_audio, 150f);

        // Assert
        _audio.Received().Position = 100f;
    }

    // ── Volume ───────────────────────────────────────────────────────────────────

    [Fact]
    public void GetVolume_ReportsPercentAndMute()
    {
        // Arrange
        _audio.Volume.Returns(0.5f);
        _audio.IsMuted.Returns(true);

        // Act
        var dto = Assert.IsType<Ok<VolumeStateDto>>(RemoteApiHandlers.GetVolume(_audio)).Value!;

        // Assert
        Assert.Equal(50, dto.Volume);
        Assert.True(dto.IsMuted);
    }

    [Fact]
    public void SetVolume_ClampsScalesAndPublishesChange()
    {
        // Arrange — the stored volume after the call drives the published event.
        _audio.Volume.Returns(1f); // 150 clamps to 100 → 1.0

        // Act
        RemoteApiHandlers.SetVolume(_audio, _bus, 150f);

        // Assert — scaled to a 0..1 fraction and a VolumeChangedEvent broadcast.
        _audio.Received().Volume = 1f;
        Assert.Single(_bus.Published.OfType<VolumeChangedEvent>());
    }

    [Fact]
    public void SetMute_SetsFlagAndPublishesChange()
    {
        // Act
        RemoteApiHandlers.SetMute(_audio, _bus, true);

        // Assert
        _audio.Received().IsMuted = true;
        Assert.Single(_bus.Published.OfType<VolumeChangedEvent>());
    }

    // ── Play / browse collection ─────────────────────────────────────────────────

    [Fact]
    public async Task PlayCollection_InvalidId_ReturnsBadRequest()
    {
        var result = await RemoteApiHandlers.PlayCollection("not-a-guid", _audio, _bus, []);
        Assert.IsType<BadRequest<string>>(result);
    }

    [Fact]
    public async Task PlayCollection_UnknownCollection_ReturnsNotFound()
    {
        // Arrange — a store that resolves nothing.
        var store = Substitute.For<ITrackStore>();
        store.GetHydratedItemAsync(Arg.Any<Guid>()).Returns((TrackCollection?)null);

        // Act
        var result = await RemoteApiHandlers.PlayCollection(Guid.NewGuid().ToString(), _audio, _bus, [store]);

        // Assert
        Assert.IsType<NotFound>(result);
    }

    [Fact]
    public async Task PlayCollection_Resolves_PublishesBrowseAndTrackChange()
    {
        // Arrange
        var collection = FakeCollection.With(tracks: new FakeTrack());
        var store = Substitute.For<ITrackStore>();
        store.GetHydratedItemAsync(collection.CollectionId).Returns(collection);

        // Act
        var result = await RemoteApiHandlers.PlayCollection(
            collection.CollectionId.ToString(), _audio, _bus, [store]);

        // Assert — browse + view-change + play-at-index-0 are all published.
        Assert.IsType<Ok>(result);
        Assert.Single(_bus.Published.OfType<MediaBrowserTrackCollectionChangedEvent>());
        Assert.Single(_bus.Published.OfType<MediaBrowserViewChangedEvent>());
        var play = Assert.Single(_bus.Published.OfType<MediaEngineTrackChangedEvent>());
        Assert.Equal(0, play.NewTrackIndex);
    }

    [Fact]
    public async Task PlayCollectionTrack_PlaysAtTheTrackIndex()
    {
        // Arrange — a two-track collection; request the second track.
        var t1 = new FakeTrack();
        var t2 = new FakeTrack();
        var collection = FakeCollection.With(tracks: new[] { t1, t2 });
        var store = Substitute.For<ITrackStore>();
        store.GetHydratedItemAsync(collection.CollectionId).Returns(collection);

        // Act
        var result = await RemoteApiHandlers.PlayCollectionTrack(
            collection.CollectionId.ToString(), t2.Id.ToString(), _bus, [store]);

        // Assert
        Assert.IsType<Ok>(result);
        Assert.Equal(1, _bus.Published.OfType<MediaEngineTrackChangedEvent>().Single().NewTrackIndex);
    }

    [Fact]
    public async Task PlayCollectionTrack_UnknownTrack_ReturnsNotFound()
    {
        // Arrange — the collection resolves but the track id isn't in it.
        var collection = FakeCollection.With(tracks: new FakeTrack());
        var store = Substitute.For<ITrackStore>();
        store.GetHydratedItemAsync(collection.CollectionId).Returns(collection);

        // Act
        var result = await RemoteApiHandlers.PlayCollectionTrack(
            collection.CollectionId.ToString(), TrackId.Generate().ToString(), _bus, [store]);

        // Assert
        Assert.IsType<NotFound>(result);
    }

    [Fact]
    public async Task BrowseCollection_Resolves_PublishesBrowseOnly()
    {
        // Arrange
        var collection = FakeCollection.With(tracks: new FakeTrack());
        var store = Substitute.For<ITrackStore>();
        store.GetHydratedItemAsync(collection.CollectionId).Returns(collection);

        // Act
        var result = await RemoteApiHandlers.BrowseCollection(collection.CollectionId.ToString(), _bus, [store]);

        // Assert — browse + view-change, but no playback (no MediaEngineTrackChangedEvent).
        Assert.IsType<Ok>(result);
        Assert.Single(_bus.Published.OfType<MediaBrowserTrackCollectionChangedEvent>());
        Assert.Empty(_bus.Published.OfType<MediaEngineTrackChangedEvent>());
    }

    // ── Search ───────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Search_BlankQuery_ReturnsBadRequest()
    {
        var result = await RemoteApiHandlers.Search("  ", null, [], CancellationToken.None);
        Assert.IsType<BadRequest<string>>(result);
    }

    [Fact]
    public async Task Search_FlattensResultsAcrossProviders()
    {
        // Arrange
        var a = StubProvider(Result("1", "album"));
        var b = StubProvider(Result("2", "track"));

        // Act
        var result = await RemoteApiHandlers.Search("query", null, [a, b], CancellationToken.None);

        // Assert
        var hits = Assert.IsType<Ok<IEnumerable<RemoteSearchResult>>>(result).Value!.ToList();
        Assert.Equal(2, hits.Count);
    }

    [Fact]
    public async Task Search_FiltersByRequestedTypes()
    {
        // Arrange — one provider returns both an album and a track; only albums are requested.
        var provider = StubProvider(Result("1", "Album"), Result("2", "Track"));

        // Act
        var result = await RemoteApiHandlers.Search("query", "album", [provider], CancellationToken.None);

        // Assert — type filtering is case-insensitive.
        var hits = Assert.IsType<Ok<IEnumerable<RemoteSearchResult>>>(result).Value!.ToList();
        Assert.Single(hits);
        Assert.Equal("1", hits[0].Id);
    }

    // ── Theme ────────────────────────────────────────────────────────────────────

    [Fact]
    public void GetTheme_ReturnsAccentHex()
    {
        // Arrange
        var accent = Substitute.For<IAccentColorResolver>();
        accent.GetAccentHex().Returns("#abcdef");

        // Act
        var dto = Assert.IsType<Ok<ThemeStateDto>>(RemoteApiHandlers.GetTheme(accent)).Value!;

        // Assert
        Assert.Equal("#abcdef", dto.Accent);
    }

    // ── Artwork ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetArtwork_InvalidId_ReturnsBadRequest()
    {
        var result = await RemoteApiHandlers.GetArtwork("not-a-guid", []);
        Assert.IsType<BadRequest<string>>(result);
    }

    [Fact]
    public async Task GetArtwork_NoArtwork_ReturnsNotFound()
    {
        // Arrange — the collection resolves but has no artwork file.
        var collection = FakeCollection.With();
        var store = Substitute.For<ITrackStore>();
        store.GetItem(collection.CollectionId).Returns(collection);

        // Act
        var result = await RemoteApiHandlers.GetArtwork(collection.CollectionId.ToString(), [store]);

        // Assert
        Assert.IsType<NotFound>(result);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────

    private static RemoteSearchResult Result(string id, string type)
    {
        return new RemoteSearchResult(id, type, "Title", null, null);
    }

    private static IRemoteSearchProvider StubProvider(params RemoteSearchResult[] results)
    {
        var provider = Substitute.For<IRemoteSearchProvider>();
        provider.SearchAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(results.AsEnumerable());
        return provider;
    }
}
