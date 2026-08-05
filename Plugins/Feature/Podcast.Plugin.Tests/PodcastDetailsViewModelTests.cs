// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Podcast.Plugin.Artwork;
using Podcast.Plugin.Data.Models;
using Podcast.Plugin.Data.Repository;
using Podcast.Plugin.Download;
using Podcast.Plugin.Episodes;
using Podcast.Plugin.Events;

namespace Podcast.Plugin.Tests;

// PodcastDetailsViewModel loads a feed's episodes (with listen state) from the DB and populates its
// Episodes collection, marshalled onto the UI thread via IDispatcher. LoadFeedAsync is the awaitable
// worker behind the fire-and-forget ShowCollection; driven with an ImmediateDispatcher its UI writes
// run inline, so after awaiting it the Episodes are observable against an in-memory PodcastContext.
public sealed class PodcastDetailsViewModelTests : IDisposable
{
    private readonly SyncBus _bus = new();
    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;

    public PodcastDetailsViewModelTests()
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

    private PodcastDetailsViewModel CreateViewModel()
        => new(
            _provider.GetRequiredService<IServiceScopeFactory>(), _bus,
            Substitute.For<IAudioPlayService>(), Substitute.For<IEpisodeDownloadService>(),
            Substitute.For<IPodcastArtworkCache>(), Substitute.For<IMediaPoolService>(),
            new ImmediateDispatcher(), NullLogger<PodcastDetailsViewModel>.Instance);

    private async Task<PodcastFeed> SubscribeFeedAsync(string name, string author, int episodeCount)
    {
        var feed = new PodcastFeed
        {
            Name = name,
            Artist = author,
            FeedUrl = "https://feed"
        };
        for (var i = 0; i < episodeCount; i++)
        {
            feed.Episodes.Add(new PodcastEpisode
            {
                EpisodeGuid = $"ep-{i}",
                Index = i,
                Name = $"Episode {i}",
                EnclosureUrl = $"https://cdn/{i}.mp3"
            });
        }

        using var scope = _provider.CreateScope();
        var subscribed = await scope.ServiceProvider.GetRequiredService<IPodcastRepository>().SubscribeAsync(feed);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<PodcastContext>>().SaveChangesAsync();
        return subscribed;
    }

    [Fact]
    public async Task LoadFeed_PopulatesEpisodesAndHeaderFromTheDatabase()
    {
        // Arrange
        var feed = await SubscribeFeedAsync("The Show", "The Host", 3);
        var vm = CreateViewModel();

        // Act
        await vm.LoadFeedAsync(feed);

        // Assert
        Assert.Equal(3, vm.Episodes.Count);
        Assert.Equal("The Show", vm.FeedName);
        Assert.Equal("The Host", vm.FeedAuthor);
    }

    [Fact]
    public async Task LoadFeed_AppliesPersistedListenState_ToEpisodeRows()
    {
        // Arrange — a feed whose first episode has a saved "played" listen state.
        var feed = await SubscribeFeedAsync("Show", "Host", 2);
        using (var scope = _provider.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IPodcastRepository>()
                .SaveListenStateAsync(new ListenState
                {
                    EpisodeGuid = "ep-0",
                    Played = true,
                    PositionSeconds = 0
                });
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork<PodcastContext>>().SaveChangesAsync();
        }

        var vm = CreateViewModel();

        // Act
        await vm.LoadFeedAsync(feed);

        // Assert — the row for the played episode reflects the persisted state.
        Assert.True(vm.Episodes[0].Played);
        Assert.False(vm.Episodes[1].Played);
    }

    [Fact]
    public async Task LoadFeed_UnknownFeed_LeavesEpisodesEmpty()
    {
        // Arrange — a feed header that was never persisted.
        var ghost = new PodcastFeed
        {
            Name = "Ghost",
            FeedUrl = "https://ghost"
        };
        ghost.CollectionId = Guid.NewGuid();
        var vm = CreateViewModel();

        // Act
        await vm.LoadFeedAsync(ghost);

        // Assert
        Assert.Empty(vm.Episodes);
    }

    [Fact]
    public async Task LibraryUpdated_AfterRelocation_RepointsOpenEpisodesToTheNewFiles()
    {
        // Arrange — a subscribed feed with one downloaded episode sitting in its original pool folder.
        var oldPath = Path.Combine(Path.GetTempPath(), "old-pool", "ep-0.mp3");
        var feed = new PodcastFeed
        {
            Name = "Show",
            Artist = "Host",
            FeedUrl = "https://feed"
        };
        feed.Episodes.Add(new PodcastEpisode
        {
            EpisodeGuid = "ep-0",
            Index = 0,
            Name = "Episode 0",
            EnclosureUrl = "https://cdn/0.mp3",
            LocalPath = oldPath
        });
        var episodeId = feed.Episodes[0].Id;

        PodcastFeed subscribed;
        using (var scope = _provider.CreateScope())
        {
            subscribed = await scope.ServiceProvider.GetRequiredService<IPodcastRepository>().SubscribeAsync(feed);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork<PodcastContext>>().SaveChangesAsync();
        }

        var vm = CreateViewModel();
        await vm.LoadFeedAsync(subscribed);

        // Precondition: the open list holds the old path, which playback resolves against.
        Assert.Equal(oldPath, vm.Episodes[0].Episode.FilePath);

        // Act — a relocation re-points the episode in the DB (its file now lives in the new pool folder),
        // then announces the library change the same way the pointer-flip node does.
        var newPath = Path.Combine(Path.GetTempPath(), "new-pool", "ep-0.mp3");
        using (var scope = _provider.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IPodcastRepository>().RelocateFeedAsync(
                subscribed.CollectionId,
                MediaPoolId.Generate(),
                new Dictionary<TrackId, string>
                {
                    [episodeId] = newPath
                });
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork<PodcastContext>>().SaveChangesAsync();
        }

        _bus.Publish(new PodcastLibraryUpdatedEvent());

        // Assert — the still-open episode now resolves to the relocated file, so it plays without a restart.
        Assert.Equal(newPath, vm.Episodes[0].Episode.FilePath);
    }

    [Fact]
    public async Task LoadFeed_CalledAgain_ReplacesPreviousEpisodes()
    {
        // Arrange
        var first = await SubscribeFeedAsync("First", "A", 2);
        var second = await SubscribeFeedAsync("Second", "B", 1);
        var vm = CreateViewModel();
        await vm.LoadFeedAsync(first);

        // Act — opening another feed rebuilds the list.
        await vm.LoadFeedAsync(second);

        // Assert
        Assert.Single(vm.Episodes);
        Assert.Equal("Second", vm.FeedName);
    }
}