// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Windows.Input;
using Albums.Plugin.Data.Models;
using Albums.Plugin.Metadata;
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Extensibility;
using Aurena.UI.TrackList;
using ReactiveUI;

namespace Albums.Plugin.Tracks;

internal class TrackViewModel : ReactiveObject, ILoudnessTrackRowViewModel
{
    private readonly TrackRowCommands _commands;
    private bool _isEditMode;

    // commands is handed the row being built, because the buttons act on it.
    public TrackViewModel(AlbumTrack track, Func<TrackViewModel, TrackRowCommands>? commands = null)
    {
        Track = track;
        Rating = track.Rating;
        Loudness = track.Loudness;
        Edit = new TrackEditBuffer(track);
        _commands = commands?.Invoke(this) ?? TrackRowCommands.None;
    }

    public AlbumTrack Track { get; }

    // The row contract wants the shared ITrack; the concrete AlbumTrack is what the album view binds to.
    ITrack ITrackRowViewModel.Track => Track;

    // The file-type badge for the row (e.g. MP3 / FLAC). The list VM resolves it once from the path through
    // the central IBadgeRegistry and sets it here (like Loudness / Rating), so it reads identically to global
    // search. Null only in isolated tests that don't exercise the badge.
    public MediaBadge? Format { get; init; }

    public bool IsEditMode
    {
        get => _isEditMode;
        set
        {
            this.RaiseAndSetIfChanged(ref _isEditMode, value);
            this.RaisePropertyChanged(nameof(IsNotEditMode));
            this.RaisePropertyChanged(nameof(ShowTrackSidecarEditor));
        }
    }

    public bool IsNotEditMode => !_isEditMode;

    public int Rating
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // The track's favourite ("love") state. Like Rating, the source of truth is the cross-cutting
    // IFavouriteService (Aud_TrackFavourite); the list VM hydrates this and writes edits back through it.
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
    }

    // Lit by the running analysis the moment this track is measured, ahead of its group's commit — the
    // badge shows the work as done while the stored value (and its figures) follow. Display only; a
    // cancelled run simply leaves it as it was found on the next load.
    public bool LoudnessMeasured
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // The edit boxes' text while the album is being edited.
    public TrackEditBuffer Edit { get; }

    public ICommand MoveUpCommand => _commands.MoveUp;

    public ICommand MoveDownCommand => _commands.MoveDown;

    public bool IsFingerprinted => !string.IsNullOrEmpty(Track.MbRecordingId);

    // The fingerprint scan's result for this row, bound as Fingerprint.*.
    public TrackFingerprintState Fingerprint { get; } = new();

    public TrackSidecar? OriginalSidecar
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasSidecar));
            this.RaisePropertyChanged(nameof(ShowTrackSidecarEditor));
            this.RaisePropertyChanged(nameof(HasSidecarChanges));
            this.RaisePropertyChanged(nameof(TrackSidecarEditorTooltip));
        }
    }

    public TrackSidecar? ProposedSidecar
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasSidecar));
            this.RaisePropertyChanged(nameof(ShowTrackSidecarEditor));
            this.RaisePropertyChanged(nameof(HasSidecarChanges));
            this.RaisePropertyChanged(nameof(TrackSidecarEditorTooltip));
        }
    }

    public bool HasSidecar => OriginalSidecar is not null || ProposedSidecar is not null;

    public bool ShowTrackSidecarEditor => _isEditMode && HasSidecar;

    // A proposal nobody has confirmed yet: there is one, and it is new or says something the saved sidecar
    // does not.
    public bool HasSidecarChanges => ProposedSidecar is { } proposed
                                     && (OriginalSidecar is not { } original || proposed.DiffersFrom(original));

    public string TrackSidecarEditorTooltip => HasSidecarChanges
        ? "Proposed metadata differs from saved — review and confirm changes"
        : "Review and edit the proposed details for this track";

    public ICommand OpenTrackSidecarEditorCommand => _commands.OpenSidecarEditor;

    public ICommand ShowInfoCommand => _commands.ShowInfo;

    public IReadOnlyList<TrackContextActionViewModel> ContextActions { get; init; } = [];
    public bool HasContextActions => ContextActions.Count > 0;

    // True only for the row that is the currently-playing track while playback is active and this
    // is the playing collection. Drives the breathing row-highlight animation in the view.
    public bool IsBreathing
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // Stamps a recording id onto the underlying track in memory and refreshes the computed
    // IsFingerprinted flag, so the view-mode badge appears immediately after a save rather than only
    // after the album is re-hydrated from the database.
    public void ApplyMbRecordingId(string? mbRecordingId)
    {
        if (string.IsNullOrEmpty(mbRecordingId) || mbRecordingId == Track.MbRecordingId)
        {
            return;
        }

        Track.MbRecordingId = mbRecordingId;
        this.RaisePropertyChanged(nameof(IsFingerprinted));
    }

    // The edit buffer, as the save has now committed it, written onto the track model so the row shows the
    // saved values without the album being re-hydrated, with the recording id the sidecar resolved (for the
    // view-mode badge).
    public void ApplyEditToTrack()
    {
        Edit.ApplyTo(Track);
        ApplyMbRecordingId((ProposedSidecar ?? OriginalSidecar)?.MbRecordingId);
    }

    public void ResetEditFields() => Edit.Reset(Track);
}
