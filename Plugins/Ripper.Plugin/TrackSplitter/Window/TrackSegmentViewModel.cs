// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using ReactiveUI;

namespace Ripper.Plugin.TrackSplitter.UI;

public class TrackSegmentViewModel : ReactiveObject
{
    public int TrackNumber { get; init; }
    public TimeSpan Start { get; init; }
    public TimeSpan End { get; init; }

    public string StartDisplay => Start.ToString(@"hh\:mm\:ss\.f");
    public string EndDisplay => End.ToString(@"hh\:mm\:ss\.f");

    public string TrackName
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool IsPlaying
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>Set by the parent VM — toggles play/stop for this specific segment.</summary>
    public ICommand? PlayCommand { get; set; }
}