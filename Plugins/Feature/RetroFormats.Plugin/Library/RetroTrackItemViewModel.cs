// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.RegularExpressions;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Extensibility;
using Aurena.UI.TrackList;
using Avalonia;
using ReactiveUI;
using RetroFormats.Plugin.Badges;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroTrackItemViewModel(
    RetroTrack track, IReadOnlyList<TrackContextActionViewModel> contextActions)
    : ReactiveObject, ITrackRowViewModel
{
    private static readonly Regex SubsongSuffix = new(@" \(\d+\)$", RegexOptions.Compiled);

    private bool _isEditMode;

    public RetroTrack Track { get; } = track;

    // The row's context-menu entries (Play Next / Add to Queue / any contributed action). Empty ⇒ no menu
    // (the code-behind cancels opening). Populated with their icons by the shared TrackContextMenu.
    public IReadOnlyList<TrackContextActionViewModel> ContextActions { get; } = contextActions;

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

    // The subsong's favourite ("love") state. Source of truth is the cross-cutting IFavouriteService
    // (Aud_TrackFavourite); the list VM hydrates this and writes edits back through it.
    public bool IsFavourite
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // Read-only loudness for the row badge (Step 3); hydrated from ILoudnessService by the list VM.
    // Null = unanalysed. No two-way write-back — loudness is machine-produced, never edited here.
    public Loudness? Loudness
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = track.Loudness;

    public int DisplayTrackNumber => Track.SubsongIndex + 1;

    public string DisplayName => Track.CustomName ?? SubsongSuffix.Replace(Track.Name, "");

    // Two pills for the row: the target machine (e.g. "AMSTRAD") and, to its right, the file format (e.g.
    // "AY"), both structured MediaBadges built through the shared RetroBadges so they colour by category and
    // read identically to global search. The machine pill is hidden when the platform is unknown; the format
    // is always known from the file. A pure Spectrum beeper tune is a .ay file that doesn't use the AY chip,
    // so it reads "BEEPER" rather than the misleading "AY" — the machine pill still says SPECTRUM beside it.
    public bool HasPlatformBadge => PlatformBadge is not null;

    public MediaBadge? PlatformBadge => RetroBadges.Platform(Track.Platform);

    public MediaBadge FormatBadge => Track.IsBeeper
        ? RetroBadges.Beeper
        : RetroBadges.FromExtension(Path.GetExtension(Track.FilePath).TrimStart('.'));

    public string EditName
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = track.CustomName ?? track.Name;

    public TrackId TrackId => Track.Id;

    // True only for the row that is the currently-playing track while playback is active and this
    // is the playing collection. Drives the breathing row-highlight animation in the view.
    public bool IsBreathing
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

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