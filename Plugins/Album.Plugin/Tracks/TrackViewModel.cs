// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Album.Plugin.Data.Models;
using Album.Plugin.Metadata;
using Avalonia;
using ReactiveUI;

namespace Album.Plugin.Tracks;

public enum TrackFingerprintStatus
{
    None,
    Running,
    Matched,
    LowConfidence,
    NoMatch,
    Failed
}

public class TrackViewModel(AlbumTrack track) : ReactiveObject
{
    private bool _isEditMode;

    public AlbumTrack Track { get; } = track;

    public bool IsEditMode
    {
        get => _isEditMode;
        set
        {
            this.RaiseAndSetIfChanged(ref _isEditMode, value);
            this.RaisePropertyChanged(nameof(IsNotEditMode));
            this.RaisePropertyChanged(nameof(RowPadding));
            this.RaisePropertyChanged(nameof(ShowTrackSidecarEditor));
            this.RaisePropertyChanged(nameof(ShowFingerprintPanel));
            this.RaisePropertyChanged(nameof(ShowFingerprintBadge));
        }
    }

    public bool IsNotEditMode => !_isEditMode;

    public int Rating
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = track.Rating;

    public Thickness RowPadding => _isEditMode ? new Thickness(0, 3, 0, 3) : new Thickness(0, 10, 0, 10);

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
            this.RaisePropertyChanged(nameof(ShowFingerprintPanel));
        }
    }

    public bool IsFingerprintScanning
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(ShowFingerprintPanel));
        }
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

    public bool ShowFingerprintBadge => _isEditMode && IsFingerprinted;

    public bool ShowFingerprintPanel => _isEditMode && (IsFingerprintScanning || FingerprintStatus is
        TrackFingerprintStatus.Matched or
        TrackFingerprintStatus.LowConfidence or
        TrackFingerprintStatus.Failed or
        TrackFingerprintStatus.NoMatch);

    public IReadOnlyList<TrackContextActionViewModel> ContextActions { get; init; } = [];
    public bool HasContextActions => ContextActions.Count > 0;

    public void ResetEditFields()
    {
        EditName = Track.Name ?? string.Empty;
        EditIndex = Math.Clamp(Track.Index, 1, 99).ToString();
        EditDiscNumber = Math.Clamp(Track.DiscNumber, 1, 99).ToString();
    }
}