// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.UI;
using Aurena.UI.Icons;
using Aurena.UI.Threading;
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

internal class PodcastsPluginViewModel : MediaPluginViewModel
{
    private readonly IPodcastArtworkCache _artworkCache;
    private readonly PodcastDetailsViewModel _detailsViewModel;
    private readonly IDispatcher _dispatcher;
    private readonly IEpisodeDownloadService _downloadService;
    private readonly ILogger<PodcastsPluginViewModel> _logger;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IPodcastSearch _search;
    private readonly PodcastSearchResultsViewModel _searchResults;
    private readonly PodcastSettings _settings;
    private CancellationTokenSource? _searchCts;

    public PodcastsPluginViewModel(
        IServiceScopeFactory scopeFactory,
        IMemoryMessageBus messageBus,
        IPodcastSearch search,
        IPodcastArtworkCache artworkCache,
        IMediaPoolService mediaPoolService,
        IEpisodeDownloadService downloadService,
        PodcastSettings settings,
        PodcastDetailsViewModel detailsViewModel,
        IDispatcher dispatcher,
        ILogger<PodcastsPluginViewModel> logger)
    {
        _scopeFactory = scopeFactory;
        _messageBus = messageBus;
        _search = search;
        _artworkCache = artworkCache;
        _mediaPoolService = mediaPoolService;
        _downloadService = downloadService;
        _settings = settings;
        _detailsViewModel = detailsViewModel;
        _dispatcher = dispatcher;
        _logger = logger;
        _searchResults = new PodcastSearchResultsViewModel(dispatcher);

        _messageBus.Subscribe<PodcastLibraryUpdatedEvent>(_ => ReloadSubscriptions())
            .BindToApplicationLifetime();
        _messageBus.SubscribeAsync<MediaPoolsChangedEvent>(_ => RefreshHasMediaPoolAsync())
            .BindToApplicationLifetime();
        _messageBus.Subscribe<PodcastRefreshStartedEvent>(OnRefreshStarted).BindToApplicationLifetime();
        _messageBus.Subscribe<PodcastRefreshProgressEvent>(OnRefreshProgress).BindToApplicationLifetime();
        _messageBus.Subscribe<PodcastRefreshCompletedEvent>(_ => OnRefreshCompleted()).BindToApplicationLifetime();

        Subscriptions.CollectionChanged += (_, _) =>
        {
            this.RaisePropertyChanged(nameof(SubscriptionCount));
            this.RaisePropertyChanged(nameof(SubscriptionCountLabel));
            this.RaisePropertyChanged(nameof(ShowSubscriptionCount));
        };
    }

    public override IconDescriptor Icon => MaterialIconKind.Podcast;

    public override string PluginName => "Podcasts";

    public override string FriendlyName => "Podcasts";

    public override bool SupportsSearch => true;

    public override ISearchResultsViewModel SearchResultsViewModel => _searchResults;

    public override IPluginDetailsViewModel DetailsViewModel => _detailsViewModel;

    public ObservableCollection<PodcastFeedViewModel> Subscriptions { get; } = [];

    public int SubscriptionCount => Subscriptions.Count;

    public string SubscriptionCountLabel =>
        $"{SubscriptionCount} Podcast{(SubscriptionCount == 1 ? string.Empty : "s")}";

    public bool ShowSubscriptionCount => !IsRefreshing && SubscriptionCount > 0;

    public bool IsBusy
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // Drives the bottom status bar while a subscription refresh runs (manual or the background loop).
    public bool IsRefreshing
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(ShowSubscriptionCount));
        }
    }

    public string RefreshStatusLabel
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string RefreshProgressText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    // 0–1 for the ProgressRing on the refresh button.
    public double RefreshProgress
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

    protected override async Task InitialiseAsync()
    {
        await RefreshHasMediaPoolAsync();
        await LoadSubscriptionsAsync();
    }

    private async Task RefreshHasMediaPoolAsync()
    {
        var pools = await _mediaPoolService.GetAllAsync();
        await _dispatcher.InvokeAsync(() => HasMediaPool = pools.Count > 0);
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
        _ = RunSearchAsync(searchTerms);
    }

    protected override void ScanForMedia()
    {
        _messageBus.Publish(new RefreshPodcastsRequestedEvent());
    }

    private void SelectFeed(PodcastFeed feed)
    {
        _messageBus.Publish(new OpenCollectionEvent(feed));
    }

    // Driven by the host's shared search box. The host throttles keystrokes, but a slow in-flight
    // request can still outlive a newer query, so each run cancels the previous one (latest wins).
    private async Task RunSearchAsync(string query)
    {
        _searchCts?.Cancel();

        if (string.IsNullOrWhiteSpace(query))
        {
            _searchResults.Clear();
            return;
        }

        var cts = new CancellationTokenSource();
        _searchCts = cts;

        await _dispatcher.InvokeAsync(() => _searchResults.IsSearching = true);
        try
        {
            var results = await _search.SearchAsync(query, cts.Token);
            var subscribedUrls = await GetSubscribedUrlsAsync();
            if (cts.IsCancellationRequested)
            {
                return;
            }

            await _dispatcher.InvokeAsync(() =>
            {
                _searchResults.Results.Clear();
                foreach (var result in results)
                {
                    _searchResults.Results.Add(new PodcastSearchResultViewModel(result, SubscribeToResultAsync)
                    {
                        IsSubscribed = subscribedUrls.Contains(result.FeedUrl)
                    });
                }
            });
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Podcast] Search failed");
        }
        finally
        {
            if (_searchCts == cts)
            {
                await _dispatcher.InvokeAsync(() => _searchResults.IsSearching = false);
                _searchCts = null;
            }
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
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork<PodcastContext>>().SaveChangesAsync();
            resultViewModel.IsSubscribed = true;

            // Close the host's search-results view and return to the subscriptions grid so the user
            // sees the podcast they just added. The host clears the search box and shows the panels.
            _messageBus.Publish(new RequestPluginTabChangeEvent(PluginName));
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
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork<PodcastContext>>().SaveChangesAsync();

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

    // Opens the feed's download folder in the OS file manager. Guarded by the same on-disk check
    // that gates the menu item, so a folder that vanished since the grid loaded is a no-op.
    private void RevealFeedLocation(PodcastFeed feed)
    {
        var directory = _downloadService.GetDownloadDirectory(feed.CollectionId, feed.DownloadPoolId);
        if (directory is not null && Directory.Exists(directory))
        {
            FileUtilities.OpenFolder(directory);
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
                IsDefault = p.IsDefault
            })
            .ToList();
    }

    private void ReloadSubscriptions()
    {
        _ = LoadSubscriptionsAsync();
    }

    private void OnRefreshStarted(PodcastRefreshStartedEvent e)
    {
        _dispatcher.Post(() =>
        {
            IsRefreshing = true;
            RefreshProgress = 0;
            RefreshProgressText = string.Empty;
            RefreshStatusLabel = "Refreshing subscriptions…";
        });
    }

    private void OnRefreshProgress(PodcastRefreshProgressEvent e)
    {
        _dispatcher.Post(() =>
        {
            RefreshStatusLabel = $"Checking {e.FeedTitle}";
            RefreshProgressText = $"{e.Current} of {e.Total}";
            RefreshProgress = e.Total > 0 ? (double)e.Current / e.Total : 0;
        });
    }

    private void OnRefreshCompleted()
    {
        _dispatcher.Post(() =>
        {
            IsRefreshing = false;
            RefreshProgress = 0;
            RefreshProgressText = string.Empty;
            RefreshStatusLabel = string.Empty;
        });
    }

    private async Task LoadSubscriptionsAsync()
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<IPodcastRepository>();
            var feeds = await repository.GetSubscriptionsAsync();

            await _dispatcher.InvokeAsync(() =>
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
                        RevealFeedLocation,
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