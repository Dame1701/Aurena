// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Events;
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
    public async Task PositionSaves_ForSameEpisode_PersistInSubmissionOrder_NotLastToComplete()
    {
        // Two listen-state saves are fired for the same episode in quick succession: an earlier progress
        // save (lower position) followed by a later played-threshold save (full duration). They must persist
        // in submission order — the newer value must win. Reproduces F7: unserialised fire-and-forget saves,
        // each on its own scope, can commit out of order and clobber the newer position with a stale one.
        var recorder = new SaveRecorder(expectedSaves: 2);
        using var connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        connection.Open();
        var services = new ServiceCollection();
        services.AddDbContext<PodcastContext>(o => o.UseSqlite(connection));
        services.AddScoped<PodcastRepository>();
        // The load path uses the real repository; the save path is intercepted so the first save can be
        // held mid-flight while the second completes, exposing any out-of-order clobber.
        services.AddScoped<IPodcastRepository>(sp =>
            new GatedSaveRepository(sp.GetRequiredService<PodcastRepository>(), recorder));
        services.AddUnitOfWork<PodcastContext>();
        using var provider = services.BuildServiceProvider();
        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<PodcastContext>().Database.EnsureCreated();
        }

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
            Duration = TimeSpan.FromSeconds(100)
        });
        PodcastFeed subscribed;
        using (var scope = provider.CreateScope())
        {
            subscribed = await scope.ServiceProvider.GetRequiredService<IPodcastRepository>()
                .SubscribeAsync(feed);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork<PodcastContext>>().SaveChangesAsync();
        }

        var vm = new PodcastDetailsViewModel(
            provider.GetRequiredService<IServiceScopeFactory>(), _bus,
            Substitute.For<IAudioPlayService>(), Substitute.For<IEpisodeDownloadService>(),
            Substitute.For<IPodcastArtworkCache>(), Substitute.For<IMediaPoolService>(),
            new ImmediateDispatcher(), NullLogger<PodcastDetailsViewModel>.Instance);
        await vm.LoadFeedAsync(subscribed);
        var trackId = vm.Episodes[0].Episode.Id;

        // Act — fire the earlier (progress) save, then the later (played-threshold) save.
        _bus.Publish(new MediaEngineTrackPositionChangedEvent(trackId, 50f, TimeSpan.FromSeconds(100)));
        _bus.Publish(new MediaEngineTrackPositionChangedEvent(trackId, 99f, TimeSpan.FromSeconds(100)));

        // Release the held first save and wait for both to settle.
        recorder.ReleaseFirstSave();
        await recorder.WhenAllSaved.WaitAsync(TimeSpan.FromSeconds(5));

        // Assert — the last persisted position is the later (played-threshold) save's full-duration value,
        // not the earlier progress save that was held and completed last.
        Assert.Equal(100.0, recorder.LastPersisted!.PositionSeconds);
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

    // Records listen-state saves and holds the first one mid-flight until released, so a test can observe
    // whether concurrent saves persist in submission order. LastPersisted is the value stored by whichever
    // save finished last — the property the ordering guarantee is asserted against.
    private sealed class SaveRecorder(int expectedSaves)
    {
        private readonly TaskCompletionSource _allSaved = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _firstGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly object _lock = new();
        private int _finished;
        private int _started;

        public ListenState? LastPersisted { get; private set; }

        public Task WhenAllSaved => _allSaved.Task;

        public async Task RecordAsync(ListenState state)
        {
            var isFirst = Interlocked.Increment(ref _started) == 1;
            if (isFirst)
            {
                await _firstGate.Task;
            }

            lock (_lock)
            {
                LastPersisted = state;
                if (++_finished == expectedSaves)
                {
                    _allSaved.TrySetResult();
                }
            }
        }

        public void ReleaseFirstSave() => _firstGate.TrySetResult();
    }

    // Delegates every read to the real repository but routes SaveListenStateAsync through the recorder so
    // the first save can be held while later ones run — surfacing any out-of-order clobber.
    private sealed class GatedSaveRepository(IPodcastRepository inner, SaveRecorder recorder) : IPodcastRepository
    {
        public Task SaveListenStateAsync(ListenState state, CancellationToken cancellationToken = default)
            => recorder.RecordAsync(state);

        public Task<IReadOnlyList<PodcastFeed>> GetSubscriptionsAsync(CancellationToken cancellationToken = default)
            => inner.GetSubscriptionsAsync(cancellationToken);

        public Task<PodcastLibrarySearchResults> SearchLibraryAsync(string query, CancellationToken cancellationToken = default)
            => inner.SearchLibraryAsync(query, cancellationToken);

        public Task<PodcastFeed?> GetFeedAsync(Guid collectionId, CancellationToken cancellationToken = default)
            => inner.GetFeedAsync(collectionId, cancellationToken);

        public Task<bool> IsSubscribedAsync(string feedUrl, CancellationToken cancellationToken = default)
            => inner.IsSubscribedAsync(feedUrl, cancellationToken);

        public Task<PodcastFeed> SubscribeAsync(PodcastFeed feed, CancellationToken cancellationToken = default)
            => inner.SubscribeAsync(feed, cancellationToken);

        public Task UnsubscribeAsync(Guid collectionId, CancellationToken cancellationToken = default)
            => inner.UnsubscribeAsync(collectionId, cancellationToken);

        public Task<MediaPoolId?> GetFeedPoolAsync(Guid collectionId, CancellationToken cancellationToken = default)
            => inner.GetFeedPoolAsync(collectionId, cancellationToken);

        public Task RelocateFeedAsync(Guid collectionId, MediaPoolId newPoolId, IReadOnlyDictionary<TrackId, string> newLocalPaths, CancellationToken cancellationToken = default)
            => inner.RelocateFeedAsync(collectionId, newPoolId, newLocalPaths, cancellationToken);

        public Task<IReadOnlyList<PodcastEpisode>> SyncEpisodesAsync(Guid collectionId, PodcastFeed freshFeed, CancellationToken cancellationToken = default)
            => inner.SyncEpisodesAsync(collectionId, freshFeed, cancellationToken);

        public Task SetEpisodeLocalPathAsync(TrackId episodeId, string localPath, CancellationToken cancellationToken = default)
            => inner.SetEpisodeLocalPathAsync(episodeId, localPath, cancellationToken);

        public Task<ListenState?> GetListenStateAsync(string episodeGuid, CancellationToken cancellationToken = default)
            => inner.GetListenStateAsync(episodeGuid, cancellationToken);
    }
}