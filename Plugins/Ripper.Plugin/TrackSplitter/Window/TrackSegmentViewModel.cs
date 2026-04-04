// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Ripper.Plugin.TrackSplitter.UI;

public class TrackSegmentViewModel
{
    public int      TrackNumber { get; init; }
    public TimeSpan Start       { get; init; }
    public TimeSpan End         { get; init; }

    public string StartDisplay => Start.ToString(@"hh\:mm\:ss\.f");
    public string EndDisplay   => End.ToString(@"hh\:mm\:ss\.f");
}
