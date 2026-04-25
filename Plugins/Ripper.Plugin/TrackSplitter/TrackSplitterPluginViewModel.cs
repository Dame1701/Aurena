// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI;
using Audora.UI.Icons;
using Material.Icons;
using Ripper.Plugin.TrackSplitter.UI;

namespace Ripper.Plugin.TrackSplitter;

public class TrackSplitterPluginViewModel : MediaPluginViewModel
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

    protected override void SortByAlbum()
    {
    }

    protected override void SortByArtist()
    {
    }

    protected override void SortByYear()
    {
    }

    protected override void SortByDateAdded()
    {
    }
}