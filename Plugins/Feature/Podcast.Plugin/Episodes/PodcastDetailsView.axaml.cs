// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using ReactiveUI.Avalonia;

namespace Podcast.Plugin.Episodes;

internal partial class PodcastDetailsView : ReactiveUserControl<PodcastDetailsViewModel>
{
    public PodcastDetailsView()
    {
        InitializeComponent();
    }
}