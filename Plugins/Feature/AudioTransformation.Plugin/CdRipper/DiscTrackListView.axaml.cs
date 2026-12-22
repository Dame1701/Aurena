// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia.Markup.Xaml;
using ReactiveUI.Avalonia;

namespace AudioTransformation.Plugin.CdRipper;

internal partial class DiscTrackListView : ReactiveUserControl<RipperPluginViewModel>
{
    public DiscTrackListView()
    {
        InitializeComponent();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }
}