// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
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

internal enum TrackFingerprintStatus
{
    None,
    Running,
    Matched,
    LowConfidence,
    NoMatch,
    Failed
}

internal class TrackViewModel(AlbumTrack track) : ReactiveObject, ILoudnessTrackRowViewModel
{
    private bool _isEditMode;

    public AlbumTrack Track { get; } = track;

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
    } = track.Rating;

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
    } = track.Loudness;

    // Lit by the running analysis the moment this track is measured, ahead of its group's commit — the
    // badge shows the work as done while the stored value (and its figures) follow. Display only; a
    // cancelled run simply leaves it as it was found on the next load.
    public bool LoudnessMeasured
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string EditName
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = track.Name;

    public string EditIndex
    {
        get;
        set
        {
            if (int.TryParse(value, out var n))
            {
                value = Math.Clamp(n, 1, 99).ToString();
            }

            this.RaiseAndSetIfChanged(ref field, value);
        }
    } = Math.Clamp(track.Index, 1, 99).ToString();

    public string EditDiscNumber
    {
        get;
        set
        {
            if (int.TryParse(value, out var n))
            {
                value = Math.Clamp(n, 1, 99).ToString();
            }

            this.RaiseAndSetIfChanged(ref field, value);
        }
    } = Math.Clamp(track.DiscNumber, 1, 99).ToString();

    public bool CanMoveUp
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool CanMoveDown
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ICommand MoveUpCommand
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = ReactiveCommand.Create(() => { });

    public ICommand MoveDownCommand
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = ReactiveCommand.Create(() => { });

    public bool IsFingerprinted => !string.IsNullOrEmpty(Track.MbRecordingId);

    public TrackFingerprintStatus FingerprintStatus
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(ShowFingerprintMatched));
            this.RaisePropertyChanged(nameof(ShowFingerprintLowConfidence));
            this.RaisePropertyChanged(nameof(ShowFingerprintFailed));
        }
    }

    public bool IsFingerprintScanning
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsScanRunning
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string FingerprintTooltip
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public MusicBrainzRecording? FingerprintRecording { get; set; }
    public ReleaseCandidate? ChosenRelease { get; set; }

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

    public bool HasSidecarChanges
    {
        get
        {
            if (ProposedSidecar is null)
            {
                return false;
            }

            if (OriginalSidecar is null)
            {
                return true;
            }

            return ProposedSidecar.Title != OriginalSidecar.Title
                   || ProposedSidecar.MbRecordingId != OriginalSidecar.MbRecordingId
                   || ProposedSidecar.TrackNumber != OriginalSidecar.TrackNumber
                   || ProposedSidecar.DiscNumber != OriginalSidecar.DiscNumber
                   || !ProposedSidecar.Genres.SequenceEqual(OriginalSidecar.Genres, StringComparer.OrdinalIgnoreCase);
        }
    }

    public string TrackSidecarEditorTooltip => HasSidecarChanges
        ? "Proposed metadata differs from saved — review and confirm changes"
        : "Review and edit the proposed sidecar metadata";

    public ICommand OpenTrackSidecarEditorCommand
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = ReactiveCommand.Create(() => { });

    public ICommand ShowInfoCommand
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = ReactiveCommand.Create(() => { });

    public bool ShowFingerprintMatched => FingerprintStatus == TrackFingerprintStatus.Matched;
    public bool ShowFingerprintLowConfidence => FingerprintStatus == TrackFingerprintStatus.LowConfidence;

    public bool ShowFingerprintFailed =>
        FingerprintStatus is TrackFingerprintStatus.Failed or TrackFingerprintStatus.NoMatch;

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

    public void ResetEditFields()
    {
        EditName = Track.Name ?? string.Empty;
        EditIndex = Math.Clamp(Track.Index, 1, 99).ToString();
        EditDiscNumber = Math.Clamp(Track.DiscNumber, 1, 99).ToString();
    }
}