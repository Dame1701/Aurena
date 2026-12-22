// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Windows.Input;
using Aurena.UI;
using ReactiveUI;

namespace AudioTransformation.Plugin.TrackSplitter;

internal class TrackSegmentViewModel : ViewModelBase
{
    public int TrackNumber { get; init; }
    public TimeSpan Start { get; init; }
    public TimeSpan End { get; init; }

    public string StartDisplay => Start.ToString(@"hh\:mm\:ss\.f");
    public string EndDisplay => End.ToString(@"hh\:mm\:ss\.f");

    public string Duration => (End - Start).ToString(@"hh\:mm\:ss\.f");

    public string TrackName
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool IsPlaying
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(IsActive));
        }
    }

    public bool IsPaused
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(IsActive));
        }
    }

    /// <summary>True when this segment is either playing or paused at a position.</summary>
    public bool IsActive => IsPlaying || IsPaused;

    /// <summary>Set by the parent VM — toggles play/pause for this specific segment.</summary>
    public ICommand? PlayCommand
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>Set by the parent VM — stops playback and resets the position cursor.</summary>
    public ICommand? StopCommand
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }
}