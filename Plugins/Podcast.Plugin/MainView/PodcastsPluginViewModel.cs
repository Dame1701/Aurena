// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.TypedIds;
using Audora.UI;
using Audora.UI.Icons;
using Avalonia.Threading;
using Material.Icons;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Podcast.Plugin.Artwork;
using Podcast.Plugin.Data.Repository;
using Podcast.Plugin.Detail;
using Podcast.Plugin.Discovery;
using Podcast.Plugin.Download;
using Podcast.Plugin.Events;
using Podcast.Plugin.Feeds;
using Podcast.Plugin.Models;
using Podcast.Plugin.Settings;
using ReactiveUI;

namespace Podcast.Plugin;

public class PodcastsPluginViewModel : MediaPluginViewModel
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IPodcastSearch _search;
    private readonly IPodcastArtworkCache _artworkCache;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly PodcastSettings _settings;
    private readonly PodcastDetailsViewModel _detailsViewModel;
    private readonly ILogger<PodcastsPluginViewModel> _logger;

    public PodcastsPluginViewModel(
        IServiceScopeFactory scopeFactory,
        IMemoryMessageBus messageBus,
        IPodcastSearch search,
        IPodcastArtworkCache artworkCache,
        IMediaPoolService mediaPoolService,
        PodcastSettings settings,
        PodcastDetailsViewModel detailsViewModel,
        ILogger<PodcastsPluginViewModel> logger)
    {
        _scopeFactory = scopeFactory;
        _messageBus = messageBus;
        _search = search;
        _artworkCache = artworkCache;
        _mediaPoolService = mediaPoolService;
        _settings = settings;
        _detailsViewModel = detailsViewModel;
        _logger = logger;

        SearchCommand = ReactiveCommand.CreateFromTask(RunSearchAsync);
        CloseSearchResultsCommand = ReactiveCommand.Create(() => { ShowingSearchResults = false; });

        _messageBus.Subscribe<PodcastLibraryUpdatedEvent>(_ => ReloadSubscriptions())
            .BindToApplicationLifetime();
        _messageBus.SubscribeAsync<MediaPoolsChangedEvent>(_ => RefreshHasMediaPoolAsync())
            .BindToApplicationLifetime();
    }

    public override IconDescriptor Icon => MaterialIconKind.Podcast;

    public override string PluginName => "Podcasts";

    public override string FriendlyName => "Podcasts";

    public override bool SupportsSearch => false;

    public override IPluginDetailsViewModel DetailsViewModel => _detailsViewModel;

    public ObservableCollection<PodcastFeedViewModel> Subscriptions { get; } = [];

    public ObservableCollection<PodcastSearchResultViewModel> SearchResults { get; } = [];

    public string SearchQuery
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool ShowingSearchResults
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsBusy
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // Gates the whole tab: podcasts require a media pool to download into. Until one exists
    // the UI shows a "create a media pool" prompt instead.
    public bool HasMediaPool
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReactiveCommand<Unit, Unit> SearchCommand { get; }

    public ReactiveCommand<Unit, Unit> CloseSearchResultsCommand { get; }

    protected override async Task InitialiseAsync()
    {
        await RefreshHasMediaPoolAsync();
        await LoadSubscriptionsAsync();
    }

    private async Task RefreshHasMediaPoolAsync()
    {
        var pools = await _mediaPoolService.GetAllAsync();
        await Dispatcher.UIThread.InvokeAsync(() => HasMediaPool = pools.Count > 0);
    }

    // The pool new subscriptions adopt: the configured default, else the app default pool,
    // else the first pool. Null only when no pools exist (the tab is gated in that case).
    private async Task<MediaPoolId?> ResolveDefaultPoolAsync()
    {
        var pools = await _mediaPoolService.GetAllAsync();
        if (pools.Count == 0)
        {
            return null;
        }

        if (_settings.DefaultPoolId is { } configured && pools.Any(p => p.Id == configured))
        {
            return configured;
        }

        return (pools.FirstOrDefault(p => p.IsDefault) ?? pools[0]).Id;
    }

    public override void PerformSearch(string searchTerms)
    {
    }

    protected override void ScanForMedia()
    {
        _messageBus.Publish(new RefreshPodcastsRequestedEvent());
    }

    private void SelectFeed(PodcastFeed feed)
    {
        _messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(feed));
        _messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.Tracks));
    }

    private async Task RunSearchAsync()
    {
        if (string.IsNullOrWhiteSpace(SearchQuery))
        {
            return;
        }

        IsBusy = true;
        try
        {
            var results = await _search.SearchAsync(SearchQuery);
            var subscribedUrls = await GetSubscribedUrlsAsync();

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                SearchResults.Clear();
                foreach (var result in results)
                {
                    SearchResults.Add(new PodcastSearchResultViewModel(result, SubscribeToResultAsync)
                    {
                        IsSubscribed = subscribedUrls.Contains(result.FeedUrl),
                    });
                }

                ShowingSearchResults = true;
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Podcast] Search failed");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task SubscribeToResultAsync(PodcastSearchResultViewModel resultViewModel)
    {
        IsBusy = true;
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<IPodcastRepository>();

            if (await repository.IsSubscribedAsync(resultViewModel.Result.FeedUrl))
            {
                resultViewModel.IsSubscribed = true;
                return;
            }

            var reader = scope.ServiceProvider.GetRequiredService<IPodcastFeedReader>();
            var feed = await reader.ReadAsync(resultViewModel.Result.FeedUrl);
            if (feed is null)
            {
                _logger.LogWarning("[Podcast] Could not read feed {FeedUrl}", resultViewModel.Result.FeedUrl);
                return;
            }

            feed.DownloadPoolId = await ResolveDefaultPoolAsync();
            await repository.SubscribeAsync(feed);
            resultViewModel.IsSubscribed = true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Podcast] Subscribe failed");
        }
        finally
        {
            IsBusy = false;
            await LoadSubscriptionsAsync();
        }
    }

    private async Task UnsubscribeFeedAsync(PodcastFeed feed)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<IPodcastRepository>();
            await repository.UnsubscribeAsync(feed.CollectionId);

            var downloadService = scope.ServiceProvider.GetRequiredService<IEpisodeDownloadService>();
            downloadService.DeleteDownloads(feed.CollectionId, feed.DownloadPoolId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Podcast] Unsubscribe failed");
        }
        finally
        {
            await LoadSubscriptionsAsync();
        }
    }

    private async Task ChangeFeedPoolAsync(PodcastFeed feed, MediaPoolId newPoolId)
    {
        IsBusy = true;
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var downloadService = scope.ServiceProvider.GetRequiredService<IEpisodeDownloadService>();
            await downloadService.MoveFeedToPoolAsync(feed.CollectionId, newPoolId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Podcast] Change media pool failed");
        }
        finally
        {
            IsBusy = false;
            await LoadSubscriptionsAsync();
        }
    }

    // Surfaces the available pools to the per-feed "change media pool" dialog.
    private async Task<IReadOnlyList<MediaPoolItem>> GetMediaPoolItemsAsync()
    {
        var pools = await _mediaPoolService.GetAllAsync();
        return pools
            .Select(p => new MediaPoolItem
            {
                Id = p.Id,
                Name = p.Name,
                RootPath = p.RootPath,
                IsDefault = p.IsDefault,
            })
            .ToList();
    }

    private void ReloadSubscriptions()
    {
        _ = LoadSubscriptionsAsync();
    }

    private async Task LoadSubscriptionsAsync()
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<IPodcastRepository>();
            var feeds = await repository.GetSubscriptionsAsync();

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                Subscriptions.Clear();
                foreach (var feed in feeds)
                {
                    Subscriptions.Add(new PodcastFeedViewModel(
                        feed,
                        SelectFeed,
                        UnsubscribeFeedAsync,
                        ChangeFeedPoolAsync,
                        GetMediaPoolItemsAsync,
                        _artworkCache));
                }
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Podcast] Failed to load subscriptions");
        }
    }

    private async Task<HashSet<string>> GetSubscribedUrlsAsync()
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IPodcastRepository>();
        var feeds = await repository.GetSubscriptionsAsync();
        return feeds.Select(f => f.FeedUrl).ToHashSet();
    }
}
