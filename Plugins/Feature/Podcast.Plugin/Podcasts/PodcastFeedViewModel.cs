// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Windows.Input;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Aurena.UI.Common;
using Microsoft.Extensions.Logging;
using Podcast.Plugin.Artwork;
using Podcast.Plugin.Data.Models;
using ReactiveUI;

namespace Podcast.Plugin.Podcasts;

// Builds a per-feed view model: the artwork cache is supplied from DI, while the owning grid view model
// passes the runtime feed and its own callbacks. Keeps the artwork-cache dependency out of the parent.
internal delegate PodcastFeedViewModel PodcastFeedViewModelFactory(
    PodcastFeed feed,
    Action<PodcastFeed> onSelect,
    Func<PodcastFeed, Task> onUnsubscribe,
    Func<PodcastFeed, MediaPoolId, Task> onChangeMediaPool,
    Func<Task<IReadOnlyList<MediaPoolItem>>> getMediaPools,
    Action<PodcastFeed> onRevealLocation);

internal sealed class PodcastFeedViewModel : ViewModelBase
{
    private readonly Func<Task<IReadOnlyList<MediaPoolItem>>> _getMediaPools;
    private readonly Func<PodcastFeed, MediaPoolId, Task> _onChangeMediaPool;
    private readonly Func<PodcastFeed, Task> _onUnsubscribe;

    public PodcastFeedViewModel(
        PodcastFeed feed,
        Action<PodcastFeed> onSelect,
        Func<PodcastFeed, Task> onUnsubscribe,
        Func<PodcastFeed, MediaPoolId, Task> onChangeMediaPool,
        Func<Task<IReadOnlyList<MediaPoolItem>>> getMediaPools,
        Action<PodcastFeed> onRevealLocation,
        IPodcastArtworkCache artworkCache,
        ILogger<PodcastFeedViewModel> logger)
    {
        Feed = feed;
        _onUnsubscribe = onUnsubscribe;
        _onChangeMediaPool = onChangeMediaPool;
        _getMediaPools = getMediaPools;
        SelectCommand = ReactiveCommand.Create(() => onSelect(Feed));
        UnsubscribeCommand = ReactiveCommand.CreateFromTask(UnsubscribeAsync);
        ChangeMediaPoolCommand = ReactiveCommand.CreateFromTask(ChangeMediaPoolAsync);
        RevealLocationCommand = ReactiveCommand.Create(() => onRevealLocation(Feed));
        // One tile's artwork, fetched from the cache (disk, then network). Nothing awaits it and the tile
        // renders its placeholder either way, so a failure would vanish without the log line.
        FireAndForget.Run(() => LoadArtworkAsync(artworkCache), logger);
    }

    public PodcastFeed Feed { get; }

    public string Name => Feed.Name;

    public string Artist => Feed.Artist;

    public string? ArtworkPath
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasArtwork));
        }
    }

    public bool HasArtwork => ArtworkPath is not null;

    public ICommand SelectCommand { get; }

    public ICommand UnsubscribeCommand { get; }

    public ICommand ChangeMediaPoolCommand { get; }

    public ICommand RevealLocationCommand { get; }

    public Func<Task<bool>>? ConfirmUnsubscribe { get; set; }

    // Set by the view: shows the pool picker dialog (pools, current selection) and returns the
    // chosen pool, or null if the user cancelled.
    public Func<IReadOnlyList<MediaPoolItem>, MediaPoolId?, Task<MediaPoolId?>>? PickMediaPool { get; set; }

    private async Task UnsubscribeAsync()
    {
        if (ConfirmUnsubscribe is not null && !await ConfirmUnsubscribe())
        {
            return;
        }

        await _onUnsubscribe(Feed);
    }

    private async Task ChangeMediaPoolAsync()
    {
        if (PickMediaPool is null)
        {
            return;
        }

        var pools = await _getMediaPools();
        if (pools.Count == 0)
        {
            return;
        }

        var chosen = await PickMediaPool(pools, Feed.DownloadPoolId);
        if (chosen is not { } poolId || poolId == Feed.DownloadPoolId)
        {
            return;
        }

        await _onChangeMediaPool(Feed, poolId);
    }

    private async Task LoadArtworkAsync(IPodcastArtworkCache artworkCache)
    {
        // When episode-level artwork lands, prefer the latest episode image here and
        // fall back to the feed image: Feed.LatestEpisodeImageUrl ?? Feed.ImageUrl.
        var path = await artworkCache.GetLocalPathAsync(Feed.ImageUrl);
        if (path is not null)
        {
            ArtworkPath = path;
        }
    }
}