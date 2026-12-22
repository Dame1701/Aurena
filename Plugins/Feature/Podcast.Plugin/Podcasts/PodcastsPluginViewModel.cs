// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.Reactive.Linq;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.UI;
using Aurena.UI.Extensions;
using Aurena.UI.Icons;
using Avalonia.Threading;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Podcast.Plugin.Data.Models;
using Podcast.Plugin.Data.Repository;
using Podcast.Plugin.Discovery;
using Podcast.Plugin.Download;
using Podcast.Plugin.Episodes;
using Podcast.Plugin.Events;
using Podcast.Plugin.Feeds;
using Podcast.Plugin.Relocation;
using Podcast.Plugin.Settings;
using Podcast.Plugin.Shared;
using ReactiveUI;

namespace Podcast.Plugin.Podcasts;

internal class PodcastsPluginViewModel : MediaLibraryPluginViewModel
{
    private readonly PodcastDetailsViewModel _detailsViewModel;
    private readonly IEpisodeDownloadService _downloadService;
    private readonly PodcastFeedViewModelFactory _feedFactory;
    private readonly ILogger<PodcastsPluginViewModel> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IPodcastSearch _search;
    private readonly PodcastSettings _settings;
    private CancellationTokenSource? _searchCts;

    public PodcastsPluginViewModel(
        IServiceScopeFactory scopeFactory,
        IMemoryMessageBus messageBus,
        IPodcastSearch search,
        PodcastFeedViewModelFactory feedFactory,
        IMediaPoolService mediaPoolService,
        IEpisodeDownloadService downloadService,
        PodcastSettings settings,
        PodcastDetailsViewModel detailsViewModel,
        PodcastSearchResultsViewModel searchResults,
        IDispatcher dispatcher,
        ILogger<PodcastsPluginViewModel> logger)
        : base(mediaPoolService, messageBus, dispatcher)
    {
        _scopeFactory = scopeFactory;
        _messageBus = messageBus;
        _search = search;
        _feedFactory = feedFactory;
        _downloadService = downloadService;
        _settings = settings;
        _detailsViewModel = detailsViewModel;
        _logger = logger;
        Discovery = searchResults;

        // Let the episode-list header show the same context menu as the grid tiles: hand the details VM a
        // feed-VM factory pre-bound to this VM's callbacks, so the menu's actions run through the same paths.
        _detailsViewModel.FeedViewModelFactory = feed => _feedFactory(
            feed,
            SelectFeed,
            UnsubscribeFromDetailsAsync,
            ChangeFeedPoolFromDetailsAsync,
            GetMediaPoolItemsAsync,
            RevealFeedLocation);

        // SubscribeAsync, not Subscribe: the reload is async, and handing the bus the Task is what lets its
        // serial queue hold the next update until this one has finished rebuilding Subscriptions. Discarding
        // it instead let a refresh-driven reload interleave with the one an unsubscribe was already running.
        _messageBus.SubscribeAsync<PodcastLibraryUpdatedEvent>(_ => LoadSubscriptionsAsync());
        _messageBus.Subscribe<PodcastRefreshStartedEvent>(OnRefreshStarted);
        _messageBus.Subscribe<PodcastRefreshProgressEvent>(OnRefreshProgress);
        _messageBus.Subscribe<PodcastRefreshCompletedEvent>(_ => OnRefreshCompleted());

        Subscriptions.CollectionChanged += (_, _) =>
        {
            this.RaisePropertyChanged(nameof(SubscriptionCount));
            this.RaisePropertyChanged(nameof(SubscriptionCountLabel));
            this.RaisePropertyChanged(nameof(ShowSubscriptionCount));
        };

        // The Podcasts tab's own discovery search (distinct from the host's global library search): this one
        // reaches out to the podcast directory to find NEW shows to subscribe to. Throttled like the global
        // box; a blank query closes the results and shows the subscriptions grid again.
        this.WhenAnyValue(x => x.DiscoveryQuery)
            .Skip(1)
            .Throttle(TimeSpan.FromMilliseconds(300))
            .DistinctUntilChanged()
            .Subscribe(query => _ = RunSearchAsync(query));
    }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.MicrophoneStage;

    public override string PluginName => "Podcasts";

    public override string FriendlyName => "Podcasts";

    public override IPluginDetailsViewModel DetailsViewModel => _detailsViewModel;

    public ObservableCollection<PodcastFeedViewModel> Subscriptions { get; } = [];

    public int SubscriptionCount => Subscriptions.Count;

    public string SubscriptionCountLabel =>
        $"{SubscriptionCount} Podcast{(SubscriptionCount == 1 ? string.Empty : "s")}";

    public bool ShowSubscriptionCount => !IsRefreshing && SubscriptionCount > 0;

    // The Podcasts tab's own discovery query — finds new shows to subscribe to (not a library search).
    public string DiscoveryQuery
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(ShowDiscovery));
        }
    } = string.Empty;

    // Shows the discovery results over the subscriptions grid while a discovery query is active.
    public bool ShowDiscovery => !string.IsNullOrWhiteSpace(DiscoveryQuery);

    // The discovery results list (the shows found in the podcast directory) for this tab's search.
    public PodcastSearchResultsViewModel Discovery { get; }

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

    // Declares that this tab owns podcast feeds, so the host can route one here from anywhere — e.g. a
    // global-search episode result clicked while another tab is selected — instead of falling back to the
    // current tab. The open path hydrates a PodcastFeed (see PodcastTrackStore).
    public override bool OwnsCollection(TrackCollection collection)
        => collection is PodcastFeed;

    // Pool presence can change while the tab is hidden, so it re-reads on each activation.
    protected override Task InitialiseAsync()
        => RefreshHasMediaPoolAsync();

    // Subscriptions are loaded once; the PodcastLibraryUpdatedEvent subscription reloads them thereafter, so
    // re-loading on every tab switch only re-populated the list needlessly.
    protected override async Task InitialiseOnceAsync()
    {
        await LoadSubscriptionsAsync();
        // Both the pool status and the subscriptions have resolved — drop the loading gate so the shared
        // empty-state page can show its "create a media pool" prompt only if a pool genuinely doesn't
        // exist, instead of flashing it while the pool status is still being read.
        await RunOnUi(() => IsLibraryLoading = false);
    }

    // The pool new subscriptions adopt. Null only when no pools exist (the tab is gated in that case).
    private async Task<MediaPoolId?> ResolveDefaultPoolAsync()
    {
        var pools = await MediaPoolService.GetAllAsync();
        return PodcastPoolSelection.Resolve(pools, _settings.DefaultPoolId)?.Id;
    }

    protected override void ScanForMedia()
    {
        _messageBus.Publish(new RefreshPodcastsRequestedEvent());
    }

    private void SelectFeed(PodcastFeed feed)
    {
        _messageBus.PublishOpenCollection(feed);
    }

    // Driven by the host's shared search box. The host throttles keystrokes, but a slow in-flight
    // request can still outlive a newer query, so each run cancels the previous one (latest wins).
    private async Task RunSearchAsync(string query)
    {
        _searchCts?.Cancel();

        if (string.IsNullOrWhiteSpace(query))
        {
            Discovery.Clear();
            return;
        }

        var cts = new CancellationTokenSource();
        _searchCts = cts;

        await RunOnUi(() => Discovery.IsSearching = true);
        try
        {
            var results = await _search.SearchAsync(query, cts.Token);
            var subscribedUrls = await GetSubscribedUrlsAsync();
            if (cts.IsCancellationRequested)
            {
                return;
            }

            await RunOnUi(() =>
            {
                Discovery.Results.ReplaceWith(results.Select(result =>
                    new PodcastSearchResultViewModel(result, SubscribeToResultAsync)
                    {
                        IsSubscribed = subscribedUrls.Contains(result.FeedUrl)
                    }));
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
                await RunOnUi(() => Discovery.IsSearching = false);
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

            // Return to the subscriptions grid so the user sees the podcast they just added: clearing the
            // discovery query hides the results overlay (ShowDiscovery) and empties the search box. Also make
            // the Podcasts tab the active host tab / panels view in case the user had navigated away.
            await RunOnUi(() => DiscoveryQuery = string.Empty);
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

    // Unsubscribe invoked from the episode-list header rather than a grid tile: after removal, return to
    // the subscriptions grid so the user isn't left viewing a feed that no longer exists. (From the grid
    // this navigation would be a no-op, so it's only wired onto the details-view path.)
    private async Task UnsubscribeFromDetailsAsync(PodcastFeed feed)
    {
        await UnsubscribeFeedAsync(feed);
        _messageBus.PublishLatest(new MediaBrowserViewChangedEvent(MediaBrowserViewType.MediaPanels));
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
            await downloadService.DeleteDownloadsAsync(feed.CollectionId, feed.DownloadPoolId);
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

    // Hand the feed's file move to the workflow engine (§12.2): the durable, recoverable
    // file-copy → pointer-flip → cleanup chain, tracked on the Workflows tab. Submission is quick; the grid
    // shows the feed at its old pool until the workflow flips the pointer and publishes
    // PodcastLibraryUpdatedEvent, which reloads it at the new location.
    // Change-pool invoked from the episode-list header: flag the details view as reassigning (so it shows a
    // "Reassigning…" spinner) before submitting the relocation, which completes asynchronously and clears the
    // flag via PodcastLibraryUpdatedEvent once the feed points at the new pool.
    private async Task ChangeFeedPoolFromDetailsAsync(PodcastFeed feed, MediaPoolId newPoolId)
    {
        var poolName = MediaPoolService.GetById(newPoolId)?.Name ?? string.Empty;
        _detailsViewModel.BeginReassign(newPoolId, poolName);
        await ChangeFeedPoolAsync(feed, newPoolId);
    }

    private async Task ChangeFeedPoolAsync(PodcastFeed feed, MediaPoolId newPoolId)
    {
        IsBusy = true;
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var relocation = scope.ServiceProvider.GetRequiredService<IPodcastRelocationService>();
            await relocation.SubmitAsync(feed.CollectionId, newPoolId);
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
        var pools = await MediaPoolService.GetAllAsync();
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

    private void OnRefreshStarted(PodcastRefreshStartedEvent e)
    {
        OnUi(() =>
        {
            IsRefreshing = true;
            RefreshProgress = 0;
            RefreshProgressText = string.Empty;
            RefreshStatusLabel = "Refreshing subscriptions…";
        });
    }

    private void OnRefreshProgress(PodcastRefreshProgressEvent e)
    {
        OnUi(() =>
        {
            RefreshStatusLabel = $"Checking {e.FeedTitle}";
            RefreshProgressText = $"{e.Current} of {e.Total}";
            RefreshProgress = e.Total > 0 ? (double)e.Current / e.Total : 0;
        });
    }

    private void OnRefreshCompleted()
    {
        OnUi(() =>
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

            await RunOnUi(() =>
            {
                Subscriptions.ReplaceWith(feeds.Select(feed => _feedFactory(
                    feed,
                    SelectFeed,
                    UnsubscribeFeedAsync,
                    ChangeFeedPoolAsync,
                    GetMediaPoolItemsAsync,
                    RevealFeedLocation)));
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