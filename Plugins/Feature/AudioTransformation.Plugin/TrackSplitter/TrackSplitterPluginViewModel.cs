// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;

namespace AudioTransformation.Plugin.TrackSplitter;

internal class TrackSplitterPluginViewModel : MediaPluginViewModel
{
    public TrackSplitterPluginViewModel(TrackSplitterViewModel splitterViewModel)
    {
        SplitterViewModel = splitterViewModel;
    }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.Scissors;
    public override string PluginName => "TrackSplitter";
    public override string FriendlyName => "Track Splitter";

    public TrackSplitterViewModel SplitterViewModel { get; }

    public override void PerformSearch(string searchTerms)
    {
    }

    protected override void ScanForMedia()
    {
    }
}