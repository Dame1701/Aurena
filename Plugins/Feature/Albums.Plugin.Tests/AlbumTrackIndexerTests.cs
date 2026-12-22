// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Albums.Plugin.Events;
using Albums.Plugin.Tracks;
using Aurena.Core.Events;
using Aurena.Core.Reconciliation;
using Aurena.Core.TrackIndex;
using Aurena.Core.TypedIds;
using Aurena.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using AlbumModel = Albums.Plugin.Data.Models.Album;
using AlbumSnapshot = Albums.Plugin.Data.Models.AlbumSnapshot;
using AlbumTrack = Albums.Plugin.Data.Models.AlbumTrack;

namespace Albums.Plugin.Tests;

public sealed class AlbumTrackIndexerTests
{
    private static readonly ArtistId SabbathId = ArtistId.Generate();
    private readonly SyncBus _bus = new();
    private readonly ITrackIndex _index = Substitute.For<ITrackIndex>();
    private readonly IReconciliationQueue _reconciliationQueue = Substitute.For<IReconciliationQueue>();
    private readonly List<(SourceId Source, IReadOnlyList<TrackId> Ids)> _removed = [];
    private readonly List<TrackFacets> _upserted = [];

    public AlbumTrackIndexerTests()
    {
        _index.UpsertAsync(Arg.Any<IReadOnlyList<TrackFacets>>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                _upserted.AddRange(ci.Arg<IReadOnlyList<TrackFacets>>());
                return Task.CompletedTask;
            });
        _index.RemoveAsync(Arg.Any<SourceId>(), Arg.Any<IReadOnlyList<TrackId>>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                _removed.Add((ci.ArgAt<SourceId>(0), ci.ArgAt<IReadOnlyList<TrackId>>(1)));
                return Task.CompletedTask;
            });
        // Report the index as warm so the background startup back-fill no-ops — these tests exercise the
        // event-driven push path, and a racing reconcile would otherwise touch the (empty) scope factory.
        _index.CountAsync(Arg.Any<SourceId>(), Arg.Any<CancellationToken>()).Returns(1);
    }

    private AlbumTrackIndexer NewIndexer()
    {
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
        track = new AlbumTrack("war-pigs.flac")
        {
            Name = "War Pigs",
            Duration = TimeSpan.FromMinutes(7)
        };
        album.Tracks.Add(track);
        return album;
    }

    [Fact]
    public void AlbumAdded_pushes_mapped_facets()
    {
        NewIndexer();
        var album = AlbumWithTrack(out var track);

        _bus.Publish(new AlbumAddedEvent(AlbumSnapshot.From(album)));

        var facet = Assert.Single(_upserted);
        Assert.Equal(AlbumFacetMapper.Source, facet.SourceId);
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

        _bus.Publish(new AlbumUpdatedEvent(AlbumSnapshot.From(album)));

        Assert.Single(_upserted);
    }

    [Fact]
    public void TracksRemoved_removes_from_index_under_album_source()
    {
        NewIndexer();
        var ids = new[]
        {
            TrackId.Generate(),
            TrackId.Generate()
        };

        _bus.Publish(new TracksRemovedEvent(ids.ToImmutableArray()));

        var (source, removed) = Assert.Single(_removed);
        Assert.Equal(AlbumFacetMapper.Source, source);
        Assert.Equal(ids, removed);
    }

    [Fact]
    public async Task A_failed_push_queues_the_album_for_retry()
    {
        _index.UpsertAsync(Arg.Any<IReadOnlyList<TrackFacets>>(), Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException("simulated index failure"));
        NewIndexer();
        var album = AlbumWithTrack(out _);

        _bus.Publish(new AlbumAddedEvent(AlbumSnapshot.From(album)));

        // The failure reason is carried through to the retry queue (the message thrown above).
        await _reconciliationQueue.Received(1)
            .EnqueueAsync("AlbumIndex", album.Id.ToString(), "simulated index failure", Arg.Any<CancellationToken>());
    }
}