// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Podcast.Plugin.Artwork;
using Podcast.Plugin.Models;
using ReactiveUI;

namespace Podcast.Plugin;

public sealed class PodcastFeedViewModel : ReactiveObject
{
    private readonly Func<PodcastFeed, Task> _onUnsubscribe;

    public PodcastFeedViewModel(
        PodcastFeed feed,
        Action<PodcastFeed> onSelect,
        Func<PodcastFeed, Task> onUnsubscribe,
        IPodcastArtworkCache artworkCache)
    {
        Feed = feed;
        _onUnsubscribe = onUnsubscribe;
        SelectCommand = ReactiveCommand.Create(() => onSelect(Feed));
        UnsubscribeCommand = ReactiveCommand.CreateFromTask(UnsubscribeAsync);
        _ = LoadArtworkAsync(artworkCache);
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

    public Func<Task<bool>>? ConfirmUnsubscribe { get; set; }

    private async Task UnsubscribeAsync()
    {
        if (ConfirmUnsubscribe is not null && !await ConfirmUnsubscribe())
        {
            return;
        }

        await _onUnsubscribe(Feed);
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
