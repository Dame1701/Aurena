// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using Aurena.UI;
using Avalonia.Threading;
using ReactiveUI;

namespace Podcast.Plugin.Discovery;

/// <summary>
///     Holds the Podcast Index discovery results shown in the Podcasts tab's own discovery search. The
///     plugin view model drives the search and populates this collection.
/// </summary>
internal sealed class PodcastSearchResultsViewModel(IDispatcher dispatcher) : ViewModelBase(dispatcher)
{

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