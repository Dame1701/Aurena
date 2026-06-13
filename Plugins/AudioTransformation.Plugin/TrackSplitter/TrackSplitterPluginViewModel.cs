// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI;
using Aurena.UI.Icons;
using Material.Icons;

namespace AudioTransformation.Plugin.TrackSplitter;

internal class TrackSplitterPluginViewModel : MediaPluginViewModel
{
    public TrackSplitterPluginViewModel(TrackSplitterViewModel splitterViewModel)
    {
        SplitterViewModel = splitterViewModel;
    }

    public override IconDescriptor Icon => MaterialIconKind.BoxCutter;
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