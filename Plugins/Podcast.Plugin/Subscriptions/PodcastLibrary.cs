// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Infrastructure.Data;
using Audora.Core.MessageBus;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Podcast.Plugin.Data.Repository;
using Podcast.Plugin.Download;
using Podcast.Plugin.Events;
using Podcast.Plugin.Feeds;
using Podcast.Plugin.Settings;

namespace Podcast.Plugin.Subscriptions;

internal sealed class PodcastLibrary : IHostedService
{
    private readonly ILogger<PodcastLibrary> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly PodcastSettings _settings;

    private CancellationTokenSource? _cts;
    private Task? _loop;

    public PodcastLibrary(
        IServiceScopeFactory scopeFactory,
        IMemoryMessageBus messageBus,
        PodcastSettings settings,
        ILogger<PodcastLibrary> logger)
    {
        _scopeFactory = scopeFactory;
        _messageBus = messageBus;
        _settings = settings;
        _logger = logger;

        _messageBus.SubscribeAsync<RefreshPodcastsRequestedEvent>(_ => RefreshAllAsync(CancellationToken.None))
            .BindToApplicationLifetime();
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using (var scope = _scopeFactory.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<PodcastContext>();
            await context.Database.MigrateAsync(cancellationToken);
        }

        _cts = new CancellationTokenSource();
        _loop = RunRefreshLoopAsync(_cts.Token);
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_cts is null)
        {
            return;
        }

        await _cts.CancelAsync();

        if (_loop is not null)
        {
            await Task.WhenAny(_loop, Task.Delay(Timeout.Infinite, cancellationToken));
        }
    }

    private async Task RunRefreshLoopAsync(CancellationToken cancellationToken)
    {
        var interval = TimeSpan.FromMinutes(Math.Max(5, _settings.RefreshIntervalMinutes));
        using var timer = new PeriodicTimer(interval);

        try
        {
            await RefreshAllAsync(cancellationToken);
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                await RefreshAllAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task RefreshAllAsync(CancellationToken cancellationToken)
    {
        if (!await _refreshLock.WaitAsync(0, cancellationToken))
        {
            return;
        }

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<IPodcastRepository>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork<PodcastContext>>();
            var reader = scope.ServiceProvider.GetRequiredService<IPodcastFeedReader>();

            var subscriptions = await repository.GetSubscriptionsAsync(cancellationToken);
            var downloadService = scope.ServiceProvider.GetRequiredService<IEpisodeDownloadService>();
            var added = 0;

            _messageBus.Publish(new PodcastRefreshStartedEvent(subscriptions.Count));

            for (var i = 0; i < subscriptions.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var feed = subscriptions[i];
                _messageBus.Publish(new PodcastRefreshProgressEvent(feed.Name, i + 1, subscriptions.Count));

                var fresh = await reader.ReadAsync(feed.FeedUrl, cancellationToken);
                if (fresh is null)
                {
                    continue;
                }

                var newEpisodes = await repository.SyncEpisodesAsync(feed.CollectionId, fresh, cancellationToken);
                // Commit per feed (matches the prior per-feed save) so one bad feed can't roll back
                // the others already synced this pass.
                await unitOfWork.SaveChangesAsync(cancellationToken);
                added += newEpisodes.Count;

                if (_settings.AutoDownload)
                {
                    foreach (var episode in newEpisodes)
                    {
                        await downloadService.DownloadAsync(episode, cancellationToken: cancellationToken);
                    }
                }
            }

            if (added > 0)
            {
                _logger.LogInformation("[Podcast] Refresh added {Count} new episode(s)", added);
                _messageBus.Publish(new PodcastLibraryUpdatedEvent());
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "[Podcast] Subscription refresh failed");
        }
        finally
        {
            _messageBus.Publish(new PodcastRefreshCompletedEvent());
            _refreshLock.Release();
        }
    }
}