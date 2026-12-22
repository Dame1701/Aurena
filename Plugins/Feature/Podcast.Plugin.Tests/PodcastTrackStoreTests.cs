// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Infrastructure.Data;
using Aurena.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Podcast.Plugin.Data.Models;
using Podcast.Plugin.Data.Repository;
using Podcast.Plugin.Podcasts;

namespace Podcast.Plugin.Tests;

// PodcastTrackStore is the podcast library's hook into the shared collection-hydration seam the remote
// browse/play uses. These cover the two behaviours the remote relies on: GetHydratedItemAsync loads a
// feed with its episodes (and returns null for an id no podcast owns, so the remote routes it to the
// store that does), and the resident summary GetItem serves the artwork endpoint is populated by the
// startup refresh.
public sealed class PodcastTrackStoreTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;

    public PodcastTrackStoreTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();
        var services = new ServiceCollection();
        services.AddDbContext<PodcastContext>(o => o.UseSqlite(_connection));
        services.AddScoped<IPodcastRepository, PodcastRepository>();
        services.AddUnitOfWork<PodcastContext>();
        _provider = services.BuildServiceProvider();
        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<PodcastContext>().Database.EnsureCreated();
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    private PodcastTrackStore CreateStore()
        => new(_provider.GetRequiredService<IServiceScopeFactory>(), new SyncBus());

    private async Task<PodcastFeed> SubscribeAsync(string name, params string[] episodeNames)
    {
        var feed = new PodcastFeed
        {
            Name = name,
            FeedUrl = $"https://{name}",
            ArtworkPath = $"/art/{name}.png"
        };
        var index = 0;
        foreach (var episodeName in episodeNames)
        {
            feed.Episodes.Add(new PodcastEpisode
            {
                EpisodeGuid = $"{name}-{index}",
                Index = index++,
                Name = episodeName,
                EnclosureUrl = $"https://{name}/{episodeName}.mp3"
            });
        }

        await using var scope = _provider.CreateAsyncScope();
        var subscribed = await scope.ServiceProvider.GetRequiredService<IPodcastRepository>().SubscribeAsync(feed);
        await scope.ServiceProvider.GetRequiredService<PodcastContext>().SaveChangesAsync();
        return subscribed;
    }

    [Fact]
    public async Task GetHydratedItem_ReturnsFeedWithEpisodes_ForKnownId()
    {
        // Arrange — a subscribed feed with two episodes.
        var feed = await SubscribeAsync("Show", "Ep One", "Ep Two");
        var store = CreateStore();

        // Act
        var hydrated = await store.GetHydratedItemAsync(feed.CollectionId);

        // Assert — the remote play path can find a track by id within the returned ordered tracks.
        Assert.NotNull(hydrated);
        Assert.Equal(feed.CollectionId, hydrated!.CollectionId);
        Assert.Equal(["Ep One", "Ep Two"], hydrated.OrderedTracks.Select(t => t.Name));
    }

    [Fact]
    public async Task GetHydratedItem_ReturnsNull_ForIdNoPodcastOwns()
    {
        var store = CreateStore();

        Assert.Null(await store.GetHydratedItemAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetItem_AfterStart_ReturnsResidentSummary_ForArtwork()
    {
        // Arrange — a subscribed feed and a store whose startup refresh has run.
        var feed = await SubscribeAsync("Show", "Ep One");
        var store = CreateStore();
        await store.StartAsync(CancellationToken.None);

        // Act
        var summary = store.GetItem(feed.CollectionId);

        // Assert — the feed (carrying its cover art path) is served synchronously.
        Assert.NotNull(summary);
        Assert.Equal(feed.CollectionId, summary!.CollectionId);
        Assert.Equal("/art/Show.png", ((PodcastFeed)summary).ArtworkPath);
    }

    [Fact]
    public void GetItem_BeforeAnyRefresh_ReturnsNull()
    {
        Assert.Null(CreateStore().GetItem(Guid.NewGuid()));
    }
}