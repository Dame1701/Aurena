// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Net;
using Aurena.Core;
using Aurena.Core.MediaLibrary;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Podcast.Plugin.Data.Models;
using Podcast.Plugin.Data.Repository;
using Podcast.Plugin.Download;

namespace Podcast.Plugin.Tests;

// EpisodeDownloadService streams an episode's enclosure to {pool}/Podcasts/{feedId}/ and records the
// local path. Tests drive it behaviourally: a fake HttpMessageHandler supplies the bytes, the download
// writes a real file under a temp pool root, the in-memory PodcastContext is the repository, and the
// returned path / persisted local path / progress are asserted.
public sealed class EpisodeDownloadServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly RecordingFileRemover _fileRemover = new();
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly MediaPool _pool;
    private readonly ServiceProvider _provider;
    private readonly string _root;
    private FakeHttpHandler _handler = new(HttpStatusCode.OK, [1, 2, 3, 4]);

    public EpisodeDownloadServiceTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"aurena-podcast-dl-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
        _pool = new MediaPool
        {
            Id = MediaPoolId.Generate(),
            Name = "Main",
            RootPath = _root
        };
        _mediaPool.GetById(_pool.Id).Returns(_pool);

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
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    private EpisodeDownloadService CreateService()
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(_handler));
        return new EpisodeDownloadService(
            factory, _provider.GetRequiredService<IServiceScopeFactory>(),
            _mediaPool, _fileRemover, NullLogger<EpisodeDownloadService>.Instance);
    }

    // Subscribes the given feed (with its episodes) into the in-memory DB so the repository can resolve
    // the download pool and persist local paths.
    private async Task<PodcastFeed> SubscribeFeedAsync(MediaPoolId? poolId, params PodcastEpisode[] episodes)
    {
        var feed = new PodcastFeed
        {
            Name = "Show",
            FeedUrl = "https://feed",
            DownloadPoolId = poolId
        };
        feed.Episodes.AddRange(episodes);
        using var scope = _provider.CreateScope();
        var subscribed = await scope.ServiceProvider.GetRequiredService<IPodcastRepository>().SubscribeAsync(feed);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<PodcastContext>>().SaveChangesAsync();
        return subscribed;
    }

    private static PodcastEpisode Episode(Guid feedId, string url = "https://cdn/ep.mp3", string guid = "ep-1")
        => new()
        {
            FeedId = feedId,
            EnclosureUrl = url,
            EpisodeGuid = guid,
            Name = "Episode"
        };

    // ── Download success ─────────────────────────────────────────────────────────

    [Fact]
    public async Task Download_WritesFileUnderFeedDirectory_AndPersistsLocalPath()
    {
        // Arrange
        _handler = new FakeHttpHandler(HttpStatusCode.OK, [10, 20, 30]);
        var feed = await SubscribeFeedAsync(_pool.Id, Episode(Guid.NewGuid()));
        var episode = feed.Episodes[0];

        // Act
        var path = await CreateService().DownloadAsync(episode);

        // Assert — the file lives under {pool}/Podcasts/{feedId}, holds the streamed bytes, and the
        // path is persisted on the episode + in the DB.
        Assert.NotNull(path);
        Assert.StartsWith(Path.Combine(_root, "Podcasts", feed.CollectionId.ToString()), path);
        Assert.Equal(new byte[]
        {
            10,
            20,
            30
        }, await File.ReadAllBytesAsync(path!));
        Assert.Equal(path, episode.LocalPath);

        using var scope = _provider.CreateScope();
        var state = await scope.ServiceProvider.GetRequiredService<IPodcastRepository>()
            .GetFeedAsync(feed.CollectionId);
        Assert.Equal(path, state!.Episodes.Single().LocalPath);
    }

    [Fact]
    public async Task Download_DerivesExtensionFromEnclosureUrl()
    {
        // Arrange
        var feed = await SubscribeFeedAsync(_pool.Id, Episode(Guid.NewGuid(), "https://cdn/show.ogg"));

        // Act
        var path = await CreateService().DownloadAsync(feed.Episodes[0]);

        // Assert
        Assert.EndsWith(".ogg", path);
    }

    [Fact]
    public async Task Download_UrlWithoutExtension_DefaultsToMp3()
    {
        // Arrange
        var feed = await SubscribeFeedAsync(_pool.Id, Episode(Guid.NewGuid(), "https://cdn/stream"));

        // Act
        var path = await CreateService().DownloadAsync(feed.Episodes[0]);

        // Assert
        Assert.EndsWith(".mp3", path);
    }

    [Fact]
    public async Task Download_ReportsProgress_WhenContentLengthKnown()
    {
        // Arrange — the fake handler sets Content-Length so progress can be computed.
        _handler = new FakeHttpHandler(HttpStatusCode.OK, new byte[2048], true);
        var feed = await SubscribeFeedAsync(_pool.Id, Episode(Guid.NewGuid()));
        var reports = new List<double>();

        // Act
        await CreateService().DownloadAsync(feed.Episodes[0], new RecordingProgress(reports));

        // Assert — progress was reported and ends at completion (1.0).
        Assert.NotEmpty(reports);
        Assert.Equal(1.0, reports[^1], 3);
    }

    [Fact]
    public async Task Download_DropsScanExclusionMarker_InTheFeedDirectory()
    {
        // Arrange
        var feed = await SubscribeFeedAsync(_pool.Id, Episode(Guid.NewGuid()));

        // Act
        await CreateService().DownloadAsync(feed.Episodes[0]);

        // Assert — the feed folder carries the marker, so the library scan skips it and its episodes never
        // become GUID-named albums.
        var feedDir = Path.Combine(_root, "Podcasts", feed.CollectionId.ToString());
        Assert.True(File.Exists(Path.Combine(feedDir, MediaScanExclusion.MarkerFileName)));
    }

    // ── Scan-exclusion backfill ──────────────────────────────────────────────────

    [Fact]
    public async Task Backfill_MarksExistingDownloadFolders_OfSubscribedFeeds()
    {
        // Arrange — a subscribed feed whose download folder already exists but is unmarked, as an install
        // predating the marker convention would have.
        var feed = await SubscribeFeedAsync(_pool.Id, Episode(Guid.NewGuid()));
        var feedDir = Path.Combine(_root, "Podcasts", feed.CollectionId.ToString());
        Directory.CreateDirectory(feedDir);
        await File.WriteAllTextAsync(Path.Combine(feedDir, "old-episode.mp3"), "x");

        // Act
        var backfill = new PodcastScanExclusionBackfill(
            _provider.GetRequiredService<IServiceScopeFactory>(), CreateService(),
            NullLogger<PodcastScanExclusionBackfill>.Instance);
        await backfill.StartAsync(CancellationToken.None);

        // Assert — the pre-existing folder is now marked, so the next scan skips it and the album prune can
        // clear any albums a past scan created from it.
        Assert.True(File.Exists(Path.Combine(feedDir, MediaScanExclusion.MarkerFileName)));
    }

    // ── Already downloaded ───────────────────────────────────────────────────────

    [Fact]
    public async Task Download_ExistingLocalFile_ReturnsItWithoutFetching()
    {
        // Arrange — the episode already points at a real file on disk.
        var existing = Path.Combine(_root, "already.mp3");
        await File.WriteAllTextAsync(existing, "cached");
        var episode = Episode(Guid.NewGuid());
        episode.LocalPath = existing;

        // Act
        var path = await CreateService().DownloadAsync(episode);

        // Assert — the cached path is returned and no HTTP request was made.
        Assert.Equal(existing, path);
        Assert.Equal(0, _handler.RequestCount);
    }

    // ── Failure handling ─────────────────────────────────────────────────────────

    [Fact]
    public async Task Download_HttpError_ReturnsNull_AndLeavesNoPartialFile()
    {
        // Arrange
        _handler = new FakeHttpHandler(HttpStatusCode.NotFound, []);
        var feed = await SubscribeFeedAsync(_pool.Id, Episode(Guid.NewGuid()));

        // Act
        var path = await CreateService().DownloadAsync(feed.Episodes[0]);

        // Assert — failure yields null and no leftover *episode* file in the feed directory (the scan
        // marker the folder is created with is expected to stay).
        Assert.Null(path);
        var feedDir = Path.Combine(_root, "Podcasts", feed.CollectionId.ToString());
        var leftover = Directory.Exists(feedDir)
            ? Directory.GetFiles(feedDir).Where(f => Path.GetFileName(f) != MediaScanExclusion.MarkerFileName)
            : [];
        Assert.Empty(leftover);
    }

    [Fact]
    public async Task Download_FeedWithNoResolvablePool_ReturnsNull()
    {
        // Arrange — the feed has no download pool, so there is nowhere to write.
        var feed = await SubscribeFeedAsync(null, Episode(Guid.NewGuid()));

        // Act / Assert
        Assert.Null(await CreateService().DownloadAsync(feed.Episodes[0]));
    }

    // ── GetDownloadDirectory ─────────────────────────────────────────────────────

    [Fact]
    public void GetDownloadDirectory_ComposesPoolPodcastsFeedPath()
    {
        // Arrange
        var feedId = Guid.NewGuid();

        // Act
        var dir = CreateService().GetDownloadDirectory(feedId, _pool.Id);

        // Assert
        Assert.Equal(Path.Combine(_root, "Podcasts", feedId.ToString()), dir);
    }

    [Fact]
    public void GetDownloadDirectory_UnresolvablePool_ReturnsNull()
    {
        Assert.Null(CreateService().GetDownloadDirectory(Guid.NewGuid(), MediaPoolId.Generate()));
    }

    // ── DeleteDownloads ──────────────────────────────────────────────────────────

    [Fact]
    public async Task DeleteDownloads_RoutesTheFeedDirectoryThroughTheFileRemover()
    {
        // The delete must go through IFileRemover (which honours the "move to Trash" preference), not a raw
        // Directory.Delete. The fake performs a real delete so we assert both the routing and the removal.
        var feedId = Guid.NewGuid();
        var dir = Path.Combine(_root, "Podcasts", feedId.ToString());
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "ep.mp3"), "x");

        await CreateService().DeleteDownloadsAsync(feedId, _pool.Id);

        Assert.Contains(dir, _fileRemover.Removed);
        Assert.False(Directory.Exists(dir));
    }

    // Stands in for the real (Infrastructure) FileRemover, which the plugin test project can't see. Records the
    // path it was asked to remove and performs a real permanent delete, so tests assert both routing and effect.
    private sealed class RecordingFileRemover : IFileRemover
    {
        public List<string> Removed { get; } = [];

        public Task RemoveAsync(string path, CancellationToken cancellationToken = default)
        {
            Removed.Add(path);
            if (Directory.Exists(path))
            {
                Directory.Delete(path, true);
            }
            else if (File.Exists(path))
            {
                File.Delete(path);
            }

            return Task.CompletedTask;
        }
    }

    // Records progress callbacks synchronously for assertion.
    private sealed class RecordingProgress(List<double> sink) : IProgress<double>
    {
        public void Report(double value)
        {
            sink.Add(value);
        }
    }

    // A test HttpMessageHandler returning a fixed status + body, counting requests.
    private sealed class FakeHttpHandler(HttpStatusCode status, byte[] body, bool withContentLength = false)
        : HttpMessageHandler
    {
        public int RequestCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            var content = new ByteArrayContent(body);
            if (!withContentLength)
            {
                content.Headers.ContentLength = null;
            }

            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = content
            });
        }
    }
}