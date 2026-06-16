using System.Collections.Immutable;
using Album.Plugin.Events;
using Album.Plugin.Tracks;
using Aurena.Core.Events;
using Aurena.Core.Reconciliation;
using Aurena.Core.SmartPlaylists;
using Aurena.Core.TypedIds;
using Aurena.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using AlbumModel = Album.Plugin.Data.Models.Album;
using AlbumTrack = Album.Plugin.Data.Models.AlbumTrack;

namespace Album.Plugin.Tests;

public sealed class AlbumTrackIndexerTests
{
    private static readonly ArtistId SabbathId = ArtistId.Generate();
    private readonly SyncBus _bus = new();
    private readonly FakeTrackIndex _index = new();
    private readonly FakeReconciliationQueue _reconciliationQueue = new();

    private AlbumTrackIndexer NewIndexer()
    {
        // Mark the index warm so the background startup back-fill no-ops — these tests exercise the
        // event-driven push path, and a racing reconcile would otherwise touch the (empty) scope factory.
        _index.Count = 1;
        var scopeFactory = new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
        var indexer = new AlbumTrackIndexer(
            _bus, _index, _reconciliationQueue, scopeFactory, NullLogger<AlbumTrackIndexer>.Instance);
        indexer.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
        return indexer;
    }

    private static AlbumModel AlbumWithTrack(out AlbumTrack track)
    {
        var album = new AlbumModel("Paranoid", "Black Sabbath", 1970)
        {
            DateAdded = DateTime.UtcNow,
            ArtistId = SabbathId
        };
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
        Assert.Equal(SabbathId, facet.ArtistId);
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

        _bus.Publish(new TracksRemovedEvent(ids.ToImmutableArray()));

        var (source, removed) = Assert.Single(_index.Removed);
        Assert.Equal("album", source);
        Assert.Equal(ids, removed);
    }

    [Fact]
    public async Task A_failed_push_queues_the_album_for_retry()
    {
        _index.FailOnUpsert = true;
        NewIndexer();
        var album = AlbumWithTrack(out _);

        _bus.Publish(new AlbumAddedEvent(album));

        var (kind, targetId) = Assert.Single(_reconciliationQueue.Enqueued);
        Assert.Equal("AlbumIndex", kind);
        Assert.Equal(album.Id.ToString(), targetId);
    }

    private sealed class FakeTrackIndex : ITrackIndex
    {
        public List<TrackFacets> Upserted { get; } = [];
        public List<(string Source, IReadOnlyList<TrackId> Ids)> Removed { get; } = [];

        // Reported by CountAsync so a test can pretend the index is already warm (skip the startup backfill).
        public int Count { get; set; }

        // When set, UpsertAsync throws so a test can exercise the failure → retry-queue path.
        public bool FailOnUpsert { get; set; }

        public Task UpsertAsync(IReadOnlyList<TrackFacets> facets, CancellationToken cancellationToken = default)
        {
            if (FailOnUpsert)
            {
                throw new InvalidOperationException("simulated index failure");
            }

            Upserted.AddRange(facets);
            return Task.CompletedTask;
        }

        public Task RemoveAsync(
            string sourceId, IReadOnlyList<TrackId> trackIds, CancellationToken cancellationToken = default)
        {
            Removed.Add((sourceId, trackIds));
            return Task.CompletedTask;
        }

        public Task<int> CountAsync(string sourceId, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(Count);
        }
    }

    private sealed class FakeReconciliationQueue : IReconciliationQueue
    {
        public List<(string Kind, string TargetId)> Enqueued { get; } = [];

        public Task EnqueueAsync(
            string kind, string targetId, string? error = null, CancellationToken cancellationToken = default)
        {
            Enqueued.Add((kind, targetId));
            return Task.CompletedTask;
        }
    }
}