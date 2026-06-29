using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Podcast.Plugin.Data.Models;
using Podcast.Plugin.Data.Repository;

namespace Podcast.Plugin.Tests;

// Exercises PodcastRepository against in-memory SQLite. Focus areas: subscribe stamps ids/timestamps
// and links episodes, unsubscribe also clears orphaned listen states, and SyncEpisodes diffs a fresh
// feed against the stored one (update existing by guid, add new, report what was added).
public sealed class PodcastRepositoryTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<PodcastContext> _options;

    public PodcastRepositoryTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();
        _options = new DbContextOptionsBuilder<PodcastContext>()
            .UseSqlite(_connection)
            .Options;

        using var context = new PodcastContext(_options);
        context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _connection.Dispose();
    }

    private PodcastContext NewContext()
        => new(_options);

    private static PodcastEpisode Episode(string guid, int index, string name)
        => new()
        {
            EpisodeGuid = guid,
            Index = index,
            Name = name,
            EnclosureUrl = $"https://example.com/{guid}.mp3"
        };

    private static PodcastFeed Feed(string name, string url, params PodcastEpisode[] episodes)
    {
        var feed = new PodcastFeed
        {
            Name = name,
            FeedUrl = url
        };
        feed.Episodes.AddRange(episodes);
        return feed;
    }

    private async Task<PodcastFeed> SubscribeAsync(PodcastFeed feed)
    {
        await using var context = NewContext();
        var subscribed = await new PodcastRepository(context).SubscribeAsync(feed);
        await context.SaveChangesAsync();
        return subscribed;
    }

    // ── Subscribe ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Subscribe_StampsCollectionIdLastCheckedAndLinksEpisodes()
    {
        // Arrange / Act
        var feed = await SubscribeAsync(Feed("Show", "https://feed", Episode("e1", 0, "Ep 1")));

        // Assert
        Assert.NotEqual(Guid.Empty, feed.CollectionId);
        Assert.NotNull(feed.LastChecked);
        await using var context = NewContext();
        var loaded = await new PodcastRepository(context).GetFeedAsync(feed.CollectionId);
        Assert.Single(loaded!.Episodes);
        Assert.Equal(feed.CollectionId, loaded.Episodes[0].FeedId);
    }

    [Fact]
    public async Task IsSubscribed_TrueOnlyForKnownFeedUrl()
    {
        // Arrange
        await SubscribeAsync(Feed("Show", "https://known"));

        // Act / Assert
        await using var context = NewContext();
        var repo = new PodcastRepository(context);
        Assert.True(await repo.IsSubscribedAsync("https://known"));
        Assert.False(await repo.IsSubscribedAsync("https://unknown"));
    }

    [Fact]
    public async Task GetSubscriptions_AreOrderedByName()
    {
        // Arrange
        await SubscribeAsync(Feed("Zeta", "https://z"));
        await SubscribeAsync(Feed("Alpha", "https://a"));
        await SubscribeAsync(Feed("Mu", "https://m"));

        // Act
        await using var context = NewContext();
        var names = (await new PodcastRepository(context).GetSubscriptionsAsync())
            .Select(f => f.Name).ToList();

        // Assert
        Assert.Equal(["Alpha", "Mu", "Zeta"], names);
    }

    // ── Unsubscribe ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task Unsubscribe_RemovesFeedAndItsListenStates()
    {
        // Arrange
        var feed = await SubscribeAsync(Feed("Show", "https://feed", Episode("e1", 0, "Ep 1")));
        await using (var context = NewContext())
        {
            await new PodcastRepository(context).SaveListenStateAsync(
                new ListenState
                {
                    EpisodeGuid = "e1",
                    PositionSeconds = 30,
                    Played = false
                });
            await context.SaveChangesAsync();
        }

        // Act
        await using (var context = NewContext())
        {
            await new PodcastRepository(context).UnsubscribeAsync(feed.CollectionId);
            await context.SaveChangesAsync();
        }

        // Assert
        await using var read = NewContext();
        var repo = new PodcastRepository(read);
        Assert.Null(await repo.GetFeedAsync(feed.CollectionId));
        Assert.Null(await repo.GetListenStateAsync("e1")); // orphaned listen state was cleared
    }

    // ── Episode sync ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task SyncEpisodes_AddsNewEpisodesAndReturnsThem()
    {
        // Arrange
        var feed = await SubscribeAsync(Feed("Show", "https://feed", Episode("e1", 0, "Ep 1")));
        var fresh = Feed("Show", "https://feed",
            Episode("e1", 0, "Ep 1"),
            Episode("e2", 1, "Ep 2"));

        // Act
        await using var context = NewContext();
        var added = await new PodcastRepository(context).SyncEpisodesAsync(feed.CollectionId, fresh);
        await context.SaveChangesAsync();

        // Assert
        Assert.Single(added);
        Assert.Equal("e2", added[0].EpisodeGuid);
    }

    [Fact]
    public async Task SyncEpisodes_UpdatesExistingEpisodeInPlace()
    {
        // Arrange
        var feed = await SubscribeAsync(Feed("Show", "https://feed", Episode("e1", 0, "Old Title")));
        var fresh = Feed("Show", "https://feed", Episode("e1", 0, "New Title"));

        // Act
        await using (var context = NewContext())
        {
            var added = await new PodcastRepository(context).SyncEpisodesAsync(feed.CollectionId, fresh);
            Assert.Empty(added); // nothing new, just an update
            await context.SaveChangesAsync();
        }

        // Assert
        await using var read = NewContext();
        var loaded = await new PodcastRepository(read).GetFeedAsync(feed.CollectionId);
        Assert.Equal("New Title", loaded!.Episodes.Single().Name);
    }

    // ── Listen state ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task SaveListenState_InsertsThenUpdates()
    {
        // Arrange — insert an initial listen state.
        await using (var context = NewContext())
        {
            await new PodcastRepository(context).SaveListenStateAsync(
                new ListenState
                {
                    EpisodeGuid = "e1",
                    PositionSeconds = 10,
                    Played = false
                });
            await context.SaveChangesAsync();
        }

        // Act — saving again for the same episode updates in place.
        await using (var context = NewContext())
        {
            await new PodcastRepository(context).SaveListenStateAsync(
                new ListenState
                {
                    EpisodeGuid = "e1",
                    PositionSeconds = 120,
                    Played = true
                });
            await context.SaveChangesAsync();
        }

        // Assert
        await using var read = NewContext();
        var state = await new PodcastRepository(read).GetListenStateAsync("e1");
        Assert.Equal(120, state!.PositionSeconds);
        Assert.True(state.Played);
    }

    // ── Local path ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task SetEpisodeLocalPath_PersistsPath()
    {
        // Arrange
        var episode = Episode("e1", 0, "Ep 1");
        var feed = await SubscribeAsync(Feed("Show", "https://feed", episode));

        // Act
        await using (var context = NewContext())
        {
            await new PodcastRepository(context).SetEpisodeLocalPathAsync(episode.Id, "/downloads/e1.mp3");
            await context.SaveChangesAsync();
        }

        // Assert
        await using var read = NewContext();
        var loaded = await new PodcastRepository(read).GetFeedAsync(feed.CollectionId);
        Assert.Equal("/downloads/e1.mp3", loaded!.Episodes.Single().LocalPath);
    }
}