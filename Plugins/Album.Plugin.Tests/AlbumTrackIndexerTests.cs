using Album.Plugin.Events;
using Album.Plugin.Tracks;
using AlbumModel = Album.Plugin.Data.Models.Album;
using AlbumTrack = Album.Plugin.Data.Models.AlbumTrack;
using Aurena.Core.Events;
using Aurena.Core.SmartPlaylists;
using Aurena.Core.TypedIds;
using Aurena.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Album.Plugin.Tests;

public sealed class AlbumTrackIndexerTests
{
    private readonly SyncBus _bus = new();
    private readonly FakeTrackIndex _index = new();

    private AlbumTrackIndexer NewIndexer()
    {
        // Mark the index warm so the background startup back-fill no-ops — these tests exercise the
        // event-driven push path, and a racing reconcile would otherwise touch the (empty) scope factory.
        _index.Count = 1;
        var scopeFactory = new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
        var indexer = new AlbumTrackIndexer(_bus, _index, scopeFactory, NullLogger<AlbumTrackIndexer>.Instance);
        indexer.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
        return indexer;
    }

    private static AlbumModel AlbumWithTrack(out AlbumTrack track)
    {
        var album = new AlbumModel("Paranoid", "Black Sabbath", 1970) { DateAdded = DateTime.UtcNow };
        album.Genres.Add("Metal");
        track = new AlbumTrack("war-pigs.flac") { Name = "War Pigs", Duration = TimeSpan.FromMinutes(7) };
        album.Tracks.Add(track);
        return album;
    }

    [Fact]
    public void AlbumAdded_pushes_mapped_facets()
    {
        NewIndexer();
        var album = AlbumWithTrack(out var track);

        _bus.Publish(new AlbumAddedEvent(album));

        var facet = Assert.Single(_index.Upserted);
        Assert.Equal("album", facet.SourceId);
        Assert.Equal(track.Id, facet.TrackId);
        Assert.Equal("War Pigs", facet.Name);
        Assert.Equal("Paranoid", facet.AlbumName);
        Assert.Equal("Black Sabbath", facet.ArtistName);
        Assert.Equal(["Metal"], facet.Genres);
        Assert.Equal(TimeSpan.FromMinutes(7), facet.Duration);
        Assert.Equal(TrackType.Music, facet.TrackType);
    }

    [Fact]
    public void AlbumUpdated_pushes_facets()
    {
        NewIndexer();
        var album = AlbumWithTrack(out _);

        _bus.Publish(new AlbumUpdatedEvent(album));

        Assert.Single(_index.Upserted);
    }

    [Fact]
    public void TracksRemoved_removes_from_index_under_album_source()
    {
        NewIndexer();
        var ids = new[] { TrackId.Generate(), TrackId.Generate() };

        _bus.Publish(new TracksRemovedEvent(ids));

        var (source, removed) = Assert.Single(_index.Removed);
        Assert.Equal("album", source);
        Assert.Equal(ids, removed);
    }

    private sealed class FakeTrackIndex : ITrackIndex
    {
        public List<TrackFacets> Upserted { get; } = [];
        public List<(string Source, IReadOnlyList<TrackId> Ids)> Removed { get; } = [];

        // Reported by CountAsync so a test can pretend the index is already warm (skip the startup backfill).
        public int Count { get; set; }

        public Task UpsertAsync(IReadOnlyList<TrackFacets> facets, CancellationToken cancellationToken = default)
        {
            Upserted.AddRange(facets);
            return Task.CompletedTask;
        }

        public Task RemoveAsync(
            string sourceId, IReadOnlyList<TrackId> trackIds, CancellationToken cancellationToken = default)
        {
            Removed.Add((sourceId, trackIds));
            return Task.CompletedTask;
        }

        public Task<int> CountAsync(string sourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Count);
    }
}
