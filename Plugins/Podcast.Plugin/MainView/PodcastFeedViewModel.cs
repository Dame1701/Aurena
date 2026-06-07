// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Podcast.Plugin.Models;
using ReactiveUI;

namespace Podcast.Plugin;

public sealed class PodcastFeedViewModel : ReactiveObject
{
    public PodcastFeedViewModel(PodcastFeed feed, Action<PodcastFeed> onSelect)
    {
        Feed = feed;
        SelectCommand = ReactiveCommand.Create(() => onSelect(Feed));
    }

    public PodcastFeed Feed { get; }

    public string Name => Feed.Name;

    public string Artist => Feed.Artist;

    public string? ImageUrl => Feed.ImageUrl;

    public ICommand SelectCommand { get; }
}
