// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using ReactiveUI.Avalonia;

namespace Podcast.Plugin.Settings;

internal partial class PodcastSettingsEditorView : ReactiveUserControl<PodcastSettingsEditorViewModel>
{
    public PodcastSettingsEditorView()
    {
        InitializeComponent();
    }
}