// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using ReactiveUI;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tracks;

internal sealed class TrackEditSession(ObservableCollection<TrackViewModel> tracks) : ReactiveObject, IDisposable
{
    private List<(string FilePath, string Name, string Index, string DiscNumber)> _originalTrackState = [];
    private CompositeDisposable _trackEditSubscriptions = new();

    public bool IsActive
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            RaiseDirtyChanged();
        }
    }

    // Set by the editor while a long mutating operation (a fingerprint scan) is in flight. Editing
    // eligibility is centralised here so every mutating command observes one rule rather than each
    // re-deriving "a scan is running"; CanSave folds it together with the dirty state.
    public bool IsLocked
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(CanSave));
        }
    }

    public string OriginalName { get; private set; } = string.Empty;

    public string OriginalArtist { get; private set; } = string.Empty;

    public string OriginalYear { get; private set; } = string.Empty;

    public string EditCollectionName
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            RaiseDirtyChanged();
            SyncCollectionFieldsToSidecars();
        }
    } = string.Empty;

    public string EditCollectionArtist
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            RaiseDirtyChanged();
            SyncCollectionFieldsToSidecars();
        }
    } = string.Empty;

    public string EditCollectionYear
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            RaiseDirtyChanged();
            SyncCollectionFieldsToSidecars();
        }
    } = string.Empty;

    public Models.AlbumSidecar? OriginalAlbumSidecar { get; set; }

    public Models.AlbumSidecar? ProposedAlbumSidecar
    {
        get;
        set
        {
            field = value;
            this.RaisePropertyChanged(nameof(HasAlbumSidecarChanges));
            this.RaisePropertyChanged(nameof(HasPendingSidecarChanges));
        }
    }

    public bool FolderSyncPending { get; set; }

    public bool HasAlbumSidecarChanges
    {
        get
        {
            if (ProposedAlbumSidecar is null)
            {
                return false;
            }

            var orig = OriginalAlbumSidecar;
            if (orig is null)
            {
                return true;
            }

            return ProposedAlbumSidecar.ReleaseName != orig.ReleaseName
                   || ProposedAlbumSidecar.ArtistName != orig.ArtistName
                   || ProposedAlbumSidecar.ReleaseDate != orig.ReleaseDate
                   || ProposedAlbumSidecar.OriginalReleaseDate != orig.OriginalReleaseDate
                   || ProposedAlbumSidecar.MbReleaseGroupId != orig.MbReleaseGroupId
                   || ProposedAlbumSidecar.MbReleaseId != orig.MbReleaseId
                   || ProposedAlbumSidecar.TotalTracks != orig.TotalTracks
                   || !ProposedAlbumSidecar.Genres.SequenceEqual(orig.Genres, StringComparer.OrdinalIgnoreCase);
        }
    }

    public bool HasPendingSidecarChanges => HasAlbumSidecarChanges || tracks.Any(vm => vm.HasSidecarChanges);

    public bool HasUnsavedChanges
    {
        get
        {
            if (!IsActive)
            {
                return false;
            }

            if (EditCollectionName != OriginalName)
            {
                return true;
            }

            if (EditCollectionArtist != OriginalArtist)
            {
                return true;
            }

            if (EditCollectionYear != OriginalYear)
            {
                return true;
            }

            if (tracks.Count != _originalTrackState.Count)
            {
                return true;
            }

            for (var i = 0; i < tracks.Count; i++)
            {
                var orig = _originalTrackState[i];
                if (tracks[i].Track.FilePath != orig.FilePath)
                {
                    return true;
                }

                if (tracks[i].EditName != orig.Name)
                {
                    return true;
                }

                if (tracks[i].EditIndex != orig.Index)
                {
                    return true;
                }

                if (tracks[i].EditDiscNumber != orig.DiscNumber)
                {
                    return true;
                }
            }

            if (tracks.Any(vm => vm.ProposedSidecar is not null))
            {
                return true;
            }

            if (ProposedAlbumSidecar is not null)
            {
                return true;
            }

            if (FolderSyncPending)
            {
                return true;
            }

            return false;
        }
    }

    // The single "can the user save right now?" rule: there are unsaved changes (which already implies an
    // active session) and no mutating operation holds the lock. Commands bind to this instead of each
    // re-combining the dirty state with a scan-running flag.
    public bool CanSave => HasUnsavedChanges && !IsLocked;

    public void Dispose()
    {
        _trackEditSubscriptions.Dispose();
    }

    public void CaptureOriginals(string name, string artist, string year)
    {
        OriginalName = name;
        OriginalArtist = artist;
        OriginalYear = year;
        RecaptureTrackState();
    }

    public void RecaptureTrackState()
    {
        _originalTrackState = tracks
            .Select(vm => (vm.Track.FilePath, vm.Track.Name, vm.Track.Index.ToString(), vm.Track.DiscNumber.ToString()))
            .ToList();
    }

    // The discard half of reordering: rows are moved live as they are dragged, so leaving edit mode
    // without saving has to put them back where they were captured — otherwise the list keeps an order
    // the album never got, and the row positions no longer agree with the album's own track order.
    // Rows the baseline never saw (a rescan added one mid-edit) have no captured position, so they end
    // up after the ones that do.
    public void RestoreOriginalOrder()
    {
        var restored = 0;

        foreach (var original in _originalTrackState)
        {
            for (var i = restored; i < tracks.Count; i++)
            {
                if (tracks[i].Track.FilePath != original.FilePath)
                {
                    continue;
                }

                if (i != restored)
                {
                    tracks.Move(i, restored);
                }

                restored++;
                break;
            }
        }
    }

    public void ResetSubscriptions()
    {
        _trackEditSubscriptions.Dispose();
        _trackEditSubscriptions = new CompositeDisposable();
    }

    public void SubscribeAll()
    {
        foreach (var vm in tracks)
        {
            SubscribeToTrackEdits(vm);
        }
    }

    public void RaiseDirtyChanged()
    {
        this.RaisePropertyChanged(nameof(HasUnsavedChanges));
        this.RaisePropertyChanged(nameof(CanSave));
    }

    private void SubscribeToTrackEdits(TrackViewModel vm)
    {
        vm.WhenAnyValue(t => t.EditName)
            .Subscribe(name =>
            {
                RaiseDirtyChanged();
                var src = vm.ProposedSidecar ?? vm.OriginalSidecar;
                if (src is null)
                {
                    return;
                }

                var updated = src.Clone();
                updated.Title = name;
                vm.ProposedSidecar = updated;
            })
            .DisposeWith(_trackEditSubscriptions);
        vm.WhenAnyValue(t => t.EditIndex)
            .Subscribe(idx =>
            {
                RaiseDirtyChanged();
                var src = vm.ProposedSidecar ?? vm.OriginalSidecar;
                if (src is not null && uint.TryParse(idx, out var tn))
                {
                    var updated = src.Clone();
                    updated.TrackNumber = tn;
                    vm.ProposedSidecar = updated;
                }
            })
            .DisposeWith(_trackEditSubscriptions);
        vm.WhenAnyValue(t => t.EditDiscNumber)
            .Subscribe(disc =>
            {
                RaiseDirtyChanged();
                var src = vm.ProposedSidecar ?? vm.OriginalSidecar;
                if (src is not null && uint.TryParse(disc, out var dn))
                {
                    var updated = src.Clone();
                    updated.DiscNumber = dn;
                    vm.ProposedSidecar = updated;
                }
            })
            .DisposeWith(_trackEditSubscriptions);

        vm.WhenAnyValue(t => t.ProposedSidecar)
            .Subscribe(_ =>
            {
                RaiseDirtyChanged();
                this.RaisePropertyChanged(nameof(HasPendingSidecarChanges));
            })
            .DisposeWith(_trackEditSubscriptions);
        vm.WhenAnyValue(t => t.OriginalSidecar)
            .Subscribe(_ => this.RaisePropertyChanged(nameof(HasPendingSidecarChanges)))
            .DisposeWith(_trackEditSubscriptions);
    }

    private void SyncCollectionFieldsToSidecars()
    {
        if (!IsActive)
        {
            return;
        }

        var src = ProposedAlbumSidecar ?? OriginalAlbumSidecar;
        if (src is null)
        {
            return;
        }

        var parsedYear = uint.TryParse(EditCollectionYear, out var yr) ? yr : 0u;
        var updated = src.Clone();
        updated.ReleaseName = EditCollectionName;
        updated.ArtistName = EditCollectionArtist;
        if (parsedYear > 0)
        {
            updated.ReleaseDate = parsedYear.ToString();
        }

        ProposedAlbumSidecar = updated;
    }
}