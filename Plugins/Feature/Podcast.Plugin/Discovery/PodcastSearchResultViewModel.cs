// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Podcast.Plugin.Discovery;
using ReactiveUI;

namespace Podcast.Plugin.Discovery;

internal sealed class PodcastSearchResultViewModel : ReactiveObject
{
    public PodcastSearchResultViewModel(PodcastSearchResult result,
        Func<PodcastSearchResultViewModel, Task> onSubscribe)
    {
        Result = result;
        SubscribeCommand = ReactiveCommand.CreateFromTask(() => onSubscribe(this));
    }

    public PodcastSearchResult Result { get; }

    public string Title => Result.Title;

    public string Author => Result.Author;

    public string? ImageUrl => Result.ImageUrl;

    public bool IsSubscribed
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ICommand SubscribeCommand { get; }
}