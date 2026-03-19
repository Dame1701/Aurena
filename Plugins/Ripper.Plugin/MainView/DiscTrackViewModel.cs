// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI;
using Ripper.Plugin.Models;

namespace Ripper.Plugin.MainView;

public class DiscTrackViewModel : ReactiveObject
{
    private bool   _isIncluded = true;
    private bool   _isEditable = true;
    private bool   _isRipping;
    private bool   _isComplete;
    private bool   _hasError;
    private double _progress;
    private string _title;
    private string _artist;

    public DiscTrackViewModel(DiscTrack track)
    {
        Track   = track;
        _title  = track.Title;
        _artist = track.Artist;
    }

    public DiscTrack Track { get; }

    public int    Number       => Track.Number;
    public string DurationText => Track.Duration.ToString(@"m\:ss");

    public string Title
    {
        get => _title;
        set
        {
            this.RaiseAndSetIfChanged(ref _title, value);
            Track.Title = value;
        }
    }

    public string Artist
    {
        get => _artist;
        set
        {
            this.RaiseAndSetIfChanged(ref _artist, value);
            Track.Artist = value;
        }
    }

    public bool IsIncluded
    {
        get => _isIncluded;
        set => this.RaiseAndSetIfChanged(ref _isIncluded, value);
    }

    /// <summary>False while a rip is in progress (disables editing).</summary>
    public bool IsEditable
    {
        get => _isEditable;
        set => this.RaiseAndSetIfChanged(ref _isEditable, value);
    }

    public bool IsRipping
    {
        get => _isRipping;
        set
        {
            this.RaiseAndSetIfChanged(ref _isRipping, value);
            this.RaisePropertyChanged(nameof(ShowProgress));
        }
    }

    public bool IsComplete
    {
        get => _isComplete;
        set
        {
            this.RaiseAndSetIfChanged(ref _isComplete, value);
            this.RaisePropertyChanged(nameof(ShowProgress));
        }
    }

    public bool HasError
    {
        get => _hasError;
        set => this.RaiseAndSetIfChanged(ref _hasError, value);
    }

    /// <summary>0–100, updated during ripping.</summary>
    public double Progress
    {
        get => _progress;
        set => this.RaiseAndSetIfChanged(ref _progress, value);
    }

    /// <summary>True while ripping or after completion — shows the progress bar.</summary>
    public bool ShowProgress => _isRipping || _isComplete;
}
