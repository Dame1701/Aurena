// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using ReactiveUI.Avalonia;

namespace Podcast.Plugin.Discovery;

internal partial class PodcastSearchResultsView : ReactiveUserControl<PodcastSearchResultsViewModel>
{
    public PodcastSearchResultsView()
    {
        InitializeComponent();
    }
}