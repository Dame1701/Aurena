// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Infrastructure.MessageBus;
using Aurena.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Podcast.Plugin.Artwork;
using Podcast.Plugin.Data.Models;
using Podcast.Plugin.Data.Repository;
using Podcast.Plugin.Discovery;
using Podcast.Plugin.Download;
using Podcast.Plugin.Episodes;
using Podcast.Plugin.Events;
using Podcast.Plugin.Podcasts;
using Podcast.Plugin.Settings;

namespace Podcast.Plugin.Tests;

// The subscriptions list is rebuilt from the database by several paths at once — the tab's first
// activation, an unsubscribe, a pool change, and a PodcastLibraryUpdatedEvent from the refresh service.
// Only the bus keeps them apart: its per-subscriber serial queue holds the next event until the current
// handler's Task completes, which is a guarantee the handler only gets if the bus can see that Task.
public sealed class PodcastsPluginViewModelTests : IDisposable
{
    private static readonly TimeSpan LaneSettleBudget = TimeSpan.FromMilliseconds(500);

    private readonly MemoryMessageBus _bus = new(NullLogger<MemoryMessageBus>.Instance);
    private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ServiceProvider _provider;

    private int _loadsCompleted;
    private int _loadsInFlight;
    private int _mostConcurrentLoads;

    public PodcastsPluginViewModelTests()
    {
        var repository = Substitute.For<IPodcastRepository>();
        repository.GetSubscriptionsAsync(Arg.Any<CancellationToken>()).Returns(_ => GatedLoadAsync());

        var services = new ServiceCollection();
        services.AddScoped(_ => repository);
        _provider = services.BuildServiceProvider();
    }

    public void Dispose()
        => _provider.Dispose();

    [Fact]
    public async Task ALibraryUpdateArrivingMidLoad_DoesNotStartASecondConcurrentLoad()
    {
        using var vm = CreateViewModel();

        // First reload, held inside the repository so the second event arrives while it is still running.
        _bus.Publish(new PodcastLibraryUpdatedEvent());
        Assert.True(await WaitUntilAsync(() => Volatile.Read(ref _loadsInFlight) == 1),
            "the first library update never reached the view model");

        _bus.Publish(new PodcastLibraryUpdatedEvent());

        // A negative to prove, so the second delivery is given a budget to happen in. Off the lane it
        // arrives at once (the handler returned the moment it discarded its Task), so this only actually
        // waits out the clock when the bug is absent.
        await WaitUntilAsync(() => Volatile.Read(ref _loadsInFlight) > 1);

        _gate.TrySetResult();
        Assert.True(await WaitUntilAsync(() => Volatile.Read(ref _loadsCompleted) == 2),
            "the second library update was never delivered");

        Assert.Equal(1, Volatile.Read(ref _mostConcurrentLoads));
    }

    private async Task<IReadOnlyList<PodcastFeed>> GatedLoadAsync()
    {
        var inFlight = Interlocked.Increment(ref _loadsInFlight);
        InterlockedExtensions.Max(ref _mostConcurrentLoads, inFlight);

        await _gate.Task;

        Interlocked.Decrement(ref _loadsInFlight);
        Interlocked.Increment(ref _loadsCompleted);
        return [];
    }

    private static async Task<bool> WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + LaneSettleBudget;
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return true;
            }

            await Task.Delay(5);
        }

        return condition();
    }

    private PodcastsPluginViewModel CreateViewModel()
    {
        var dispatcher = new ImmediateDispatcher();
        var scopeFactory = _provider.GetRequiredService<IServiceScopeFactory>();

        return new PodcastsPluginViewModel(
            scopeFactory,
            _bus,
            Substitute.For<IPodcastSearch>(),
            (feed, _, _, _, _, _) => throw new InvalidOperationException(
                $"No feed view model should be built for '{feed.Name}' — this test loads an empty library."),
            Substitute.For<IMediaPoolService>(),
            Substitute.For<IEpisodeDownloadService>(),
            new PodcastSettings(),
            new PodcastDetailsViewModel(
                scopeFactory, _bus,
                Substitute.For<IAudioPlayService>(), Substitute.For<IEpisodeDownloadService>(),
                Substitute.For<IPodcastArtworkCache>(), Substitute.For<IMediaPoolService>(),
                dispatcher, NullLogger<PodcastDetailsViewModel>.Instance),
            new PodcastSearchResultsViewModel(dispatcher),
            dispatcher,
            NullLogger<PodcastsPluginViewModel>.Instance);
    }
}

// Interlocked has no Max; a compare-exchange loop is the standard stand-in for one.
internal static class InterlockedExtensions
{
    public static void Max(ref int target, int value)
    {
        var seen = Volatile.Read(ref target);
        while (value > seen)
        {
            var original = Interlocked.CompareExchange(ref target, value, seen);
            if (original == seen)
            {
                return;
            }

            seen = original;
        }
    }
}
