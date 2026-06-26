// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.RegularExpressions;
using Aurena.Core.TypedIds;
using Aurena.UI.TrackList;
using Avalonia;
using ReactiveUI;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroTrackItemViewModel(RetroTrack track) : ReactiveObject, ITrackRowViewModel
{
    private static readonly Regex SubsongSuffix = new(@" \(\d+\)$", RegexOptions.Compiled);

    private bool _isEditMode;

    public RetroTrack Track { get; } = track;

    public TrackId TrackId => Track.Id;

    public bool IsEditMode
    {
        get => _isEditMode;
        set
        {
            this.RaiseAndSetIfChanged(ref _isEditMode, value);
            this.RaisePropertyChanged(nameof(IsNotEditMode));
            this.RaisePropertyChanged(nameof(RowPadding));
        }
    }

    public bool IsNotEditMode => !_isEditMode;
    public Thickness RowPadding => _isEditMode ? new Thickness(0, 3, 0, 3) : new Thickness(0, 10, 0, 10);

    public int Rating
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = track.Rating;

    // True only for the row that is the currently-playing track while playback is active and this
    // is the playing collection. Drives the breathing row-highlight animation in the view.
    public bool IsBreathing
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int DisplayTrackNumber => Track.SubsongIndex + 1;

    public string DisplayName => Track.CustomName ?? SubsongSuffix.Replace(Track.Name, "");

    public string EditName
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = track.CustomName ?? track.Name;

    public void RaiseDisplayNameChanged()
    {
        this.RaisePropertyChanged(nameof(DisplayName));
    }

    public void ResetEditFields()
    {
        EditName = Track.CustomName ?? Track.Name;
    }

    public void ApplyEdits()
    {
        var trimmed = EditName.Trim();
        Track.CustomName = string.IsNullOrEmpty(trimmed) || trimmed == Track.Name ? null : trimmed;
    }
}