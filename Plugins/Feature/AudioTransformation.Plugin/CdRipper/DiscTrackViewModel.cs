// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Windows.Input;
using AudioTransformation.Plugin.Data.Models;
using Aurena.UI;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;

namespace AudioTransformation.Plugin.CdRipper;

internal class DiscTrackViewModel : ViewModelBase
{
    private string _artist;
    private bool _isComplete;
    private bool _isPlaying;
    private bool _isRipping;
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
    public TimeSpan Duration => Track.Duration;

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
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;

    public bool IsPlaying
    {
        get => _isPlaying;
        set
        {
            this.RaiseAndSetIfChanged(ref _isPlaying, value);
            this.RaisePropertyChanged(nameof(PreviewIcon));
        }
    }

    public IconDescriptor PreviewIcon => _isPlaying ? PackIconPhosphorIconsKind.Stop : PackIconPhosphorIconsKind.Play;

    /// <summary>False while a rip is in progress (disables editing).</summary>
    public bool IsEditable
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;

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
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string ErrorMessage
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    /// <summary>0–100, updated during ripping.</summary>
    public double Progress
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>True while ripping or after completion — shows the progress bar.</summary>
    public bool ShowProgress => _isRipping || _isComplete;
}