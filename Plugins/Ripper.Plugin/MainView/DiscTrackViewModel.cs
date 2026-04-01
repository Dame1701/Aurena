// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Material.Icons;
using ReactiveUI;
using Ripper.Plugin.Models;

namespace Ripper.Plugin.MainView;

public class DiscTrackViewModel : ReactiveObject
{
    private string _artist;
    private bool _hasError;
    private bool _isComplete;
    private bool _isEditable = true;
    private bool _isIncluded = true;
    private bool _isPlaying;
    private bool _isRipping;
    private double _progress;
    private string _title;

    public DiscTrackViewModel(DiscTrack track, Func<DiscTrackViewModel, Task> togglePreview)
    {
        Track = track;
        _title = track.Title;
        _artist = track.Artist;
        TogglePreviewCommand = ReactiveCommand.CreateFromTask(() => togglePreview(this));
    }

    public DiscTrack Track { get; }
    public ICommand TogglePreviewCommand { get; }

    public int Number => Track.Number;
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

    public bool IsPlaying
    {
        get => _isPlaying;
        set
        {
            this.RaiseAndSetIfChanged(ref _isPlaying, value);
            this.RaisePropertyChanged(nameof(PreviewIcon));
        }
    }

    public MaterialIconKind PreviewIcon => _isPlaying ? MaterialIconKind.Stop : MaterialIconKind.Play;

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