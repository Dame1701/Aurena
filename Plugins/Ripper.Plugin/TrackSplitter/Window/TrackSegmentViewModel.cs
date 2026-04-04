// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using ReactiveUI;

namespace Ripper.Plugin.TrackSplitter.UI;

public class TrackSegmentViewModel : ReactiveObject
{
    private bool   _isPlaying;
    private string _trackName = string.Empty;

    public int      TrackNumber { get; init; }
    public TimeSpan Start       { get; init; }
    public TimeSpan End         { get; init; }

    public string StartDisplay => Start.ToString(@"hh\:mm\:ss\.f");
    public string EndDisplay   => End.ToString(@"hh\:mm\:ss\.f");

    public string TrackName
    {
        get => _trackName;
        set => this.RaiseAndSetIfChanged(ref _trackName, value);
    }

    public bool IsPlaying
    {
        get => _isPlaying;
        set => this.RaiseAndSetIfChanged(ref _isPlaying, value);
    }

    /// <summary>Set by the parent VM — toggles play/stop for this specific segment.</summary>
    public ICommand? PlayCommand { get; set; }
}
