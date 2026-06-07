// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using Audora.Core.Events;
using Audora.Core.MessageBus;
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
using ReactiveUI;

namespace Podcast.Plugin;

public class PodcastsPluginViewModel : MediaPluginViewModel
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IPodcastSearch _search;
    private readonly IPodcastArtworkCache _artworkCache;
    private readonly PodcastDetailsViewModel _detailsViewModel;
    private readonly ILogger<PodcastsPluginViewModel> _logger;

    public PodcastsPluginViewModel(
        IServiceScopeFactory scopeFactory,
        IMemoryMessageBus messageBus,
        IPodcastSearch search,
        IPodcastArtworkCache artworkCache,
        PodcastDetailsViewModel detailsViewModel,
        ILogger<PodcastsPluginViewModel> logger)
    {
        _scopeFactory = scopeFactory;
        _messageBus = messageBus;
        _search = search;
        _artworkCache = artworkCache;
        _detailsViewModel = detailsViewModel;
        _logger = logger;

        SearchCommand = ReactiveCommand.CreateFromTask(RunSearchAsync);
        CloseSearchResultsCommand = ReactiveCommand.Create(() => { ShowingSearchResults = false; });

        _messageBus.Subscribe<PodcastLibraryUpdatedEvent>(_ => ReloadSubscriptions())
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

    public ReactiveCommand<Unit, Unit> SearchCommand { get; }

    public ReactiveCommand<Unit, Unit> CloseSearchResultsCommand { get; }

    protected override async Task InitialiseAsync()
    {
        await LoadSubscriptionsAsync();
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
            downloadService.DeleteDownloads(feed.CollectionId);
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
                    Subscriptions.Add(new PodcastFeedViewModel(feed, SelectFeed, UnsubscribeFeedAsync, _artworkCache));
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
