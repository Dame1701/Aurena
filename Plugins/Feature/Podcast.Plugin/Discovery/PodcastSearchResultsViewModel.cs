// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using Aurena.UI;
using Aurena.UI.Threading;
using Avalonia.Threading;
using ReactiveUI;

namespace Podcast.Plugin.Discovery;

/// <summary>
///     Holds the Podcast Index discovery results shown in the host's search-results area while the
///     Podcasts tab is active. The plugin view model drives the search and populates this collection.
/// </summary>
internal sealed class PodcastSearchResultsViewModel : ViewModelBase, ISearchResultsViewModel
{

    public PodcastSearchResultsViewModel(IDispatcher dispatcher)
        : base(dispatcher)
    {
    }

    public ObservableCollection<PodcastSearchResultViewModel> Results { get; } = [];

    public bool IsSearching
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public void Clear()
    {
        RunOnUi(() =>
        {
            Results.Clear();
            IsSearching = false;
        });
    }
}