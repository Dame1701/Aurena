// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.Playback;
using Aurena.Infrastructure.Data;
using Aurena.Testing;
using Jukebox.Plugin.Data.Repository;
using Jukebox.Plugin.Jukebox;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Jukebox.Plugin.Tests;

// Restoring the persisted jukebox queue must drop entries whose collection (or the track within it) is gone —
// a collection deleted, or a media pool removed, since the queue was saved. The entry carries a denormalised
// title, so without the filter a phantom would sit in the visible queue until it reached the head and was
// skipped. Exercised end-to-end: a real (in-memory) queue store, a fake track store standing in for the
// library.
public sealed class JukeboxRestoreTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;
    private readonly ITrackStore _store = Substitute.For<ITrackStore>();

    public JukeboxRestoreTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();

        var services = new ServiceCollection();
        services.AddDbContext<JukeboxContext>(o => o.UseSqlite(_connection));
        services.AddScoped<IJukeboxRepository, JukeboxRepository>();
        services.AddUnitOfWork<JukeboxContext>();
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<JukeboxContext>().Database.EnsureCreated();
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task Restore_keeps_entries_whose_collection_still_exists_and_drops_the_rest()
    {
        var liveCollection = Guid.NewGuid();
        var goneCollection = Guid.NewGuid();
        HasCollection(liveCollection, trackCount: 3);
        HasNoCollection(goneCollection); // deleted: the store resolves it nowhere

        await SeedQueueAsync(
            Entry("keep", liveCollection, trackIndex: 1),
            Entry("drop-collection-gone", goneCollection, trackIndex: 0));

        var service = NewService();
        await service.StartAsync(CancellationToken.None);
        try
        {
            Assert.Equal(["keep"], service.Queue.Select(e => e.Username));
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Restore_drops_an_entry_whose_track_index_is_now_out_of_range()
    {
        // The collection survives but has been trimmed to two tracks; an entry pointing at index 5 is stale.
        var collection = Guid.NewGuid();
        HasCollection(collection, trackCount: 2);

        await SeedQueueAsync(
            Entry("keep", collection, trackIndex: 0),
            Entry("drop-index-gone", collection, trackIndex: 5));

        var service = NewService();
        await service.StartAsync(CancellationToken.None);
        try
        {
            var entry = Assert.Single(service.Queue);
            Assert.Equal("keep", entry.Username);
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
        }
    }

    private void HasCollection(Guid collectionId, int trackCount)
    {
        var collection = new TrackCollection
        {
            CollectionId = collectionId,
            OrderedTracks = Enumerable.Range(0, trackCount)
                .Select(i => SharedTestData.Track(index: i, name: $"T{i}")).ToList()
        };
        _store.GetHydratedItemAsync(collectionId).Returns(collection);
        _store.GetItem(collectionId).Returns(collection);
    }

    // A deleted collection resolves to null everywhere — mirror the real store, since an unconfigured
    // NSubstitute method would auto-return a bare TrackCollection (with a null OrderedTracks) instead.
    private void HasNoCollection(Guid collectionId)
    {
        _store.GetHydratedItemAsync(collectionId).Returns((TrackCollection?)null);
        _store.GetItem(collectionId).Returns((TrackCollection?)null);
    }

    private JukeboxService NewService()
        => new(new SyncBus(), Substitute.For<IAudioPlayService>(), [_store],
            _provider.GetRequiredService<IServiceScopeFactory>(),
            new JukeboxSettings { CooldownEnabled = false }, NullLogger<JukeboxService>.Instance);

    private async Task SeedQueueAsync(params JukeboxEntry[] entries)
    {
        using var scope = _provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IJukeboxRepository>().ReplaceQueueAsync(entries);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<JukeboxContext>>().SaveChangesAsync();
    }

    private static JukeboxEntry Entry(string username, Guid collectionId, int trackIndex)
        => new(
            Guid.NewGuid(), $"{username}-id", username, collectionId, trackIndex,
            $"{username}-track", null, null, null, null, DateTime.UtcNow);
}
