// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using Audora.UI;
using Avalonia.Threading;
using ReactiveUI;

namespace Podcast.Plugin;

/// <summary>
///     Holds the Podcast Index discovery results shown in the host's search-results area while the
///     Podcasts tab is active. The plugin view model drives the search and populates this collection.
/// </summary>
public sealed class PodcastSearchResultsViewModel : ReactiveObject, ISearchResultsViewModel
{
    public ObservableCollection<PodcastSearchResultViewModel> Results { get; } = [];

    public bool IsSearching
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public void Clear()
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            Results.Clear();
            IsSearching = false;
        });
    }
}
