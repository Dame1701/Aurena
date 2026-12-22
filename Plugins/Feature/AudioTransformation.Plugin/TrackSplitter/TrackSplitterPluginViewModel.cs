// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;

namespace AudioTransformation.Plugin.TrackSplitter;

internal class TrackSplitterPluginViewModel(TrackSplitterViewModel splitterViewModel) : MediaPluginViewModel
{
    public override IconDescriptor Icon => PackIconPhosphorIconsKind.Scissors;
    public override string PluginName => "TrackSplitter";
    public override string FriendlyName => "Track Splitter";

    public TrackSplitterViewModel SplitterViewModel { get; } = splitterViewModel;

    protected override void ScanForMedia()
    {
    }
}