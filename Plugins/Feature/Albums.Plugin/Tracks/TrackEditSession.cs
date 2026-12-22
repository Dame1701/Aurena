// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using ReactiveUI;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tracks;

// moveTrack is how the session puts a row back where it was when an edit is abandoned: the list owns the rows,
// so the session asks it to move one rather than holding the list to mutate.
internal sealed class TrackEditSession(IReadOnlyList<TrackViewModel> tracks, Action<int, int> moveTrack)
    : ReactiveObject, IDisposable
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

    public AlbumSidecar? OriginalAlbumSidecar { get; set; }

    public AlbumSidecar? ProposedAlbumSidecar
    {
        get;
        set
        {
            field = value;
            this.RaisePropertyChanged(nameof(HasAlbumSidecarChanges));
            this.RaisePropertyChanged(nameof(HasPendingSidecarChanges));
        }
    }

    // The user asked for the album folder to be renamed to match the metadata on the next save.
    public bool FolderSyncPending
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(FolderSyncRequired));
            RaiseDirtyChanged();
        }
    }

    // The album's folder no longer matches its metadata, as found when the editor loaded it.
    public bool FolderOutOfSync
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(FolderSyncRequired));
        }
    }

    // True while the view should offer the one-click folder sync: out of step and not yet requested.
    public bool FolderSyncRequired => FolderOutOfSync && !FolderSyncPending;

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

                if (tracks[i].Edit.Name != orig.Name)
                {
                    return true;
                }

                if (tracks[i].Edit.Index != orig.Index)
                {
                    return true;
                }

                if (tracks[i].Edit.DiscNumber != orig.DiscNumber)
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

    // Starts an edit of a collection: the header fields and the per-track edit fields take their saved
    // values, the baseline is captured, and edits start flowing into the dirty state and the sidecar
    // proposals. The header fields are set before IsActive so that filling them in does not itself
    // propose an album sidecar.
    public void Begin(string name, string artist, string year)
    {
        StopListening();
        FolderSyncPending = false;
        FolderOutOfSync = false;

        EditCollectionName = name;
        EditCollectionArtist = artist;
        EditCollectionYear = year;

        OriginalAlbumSidecar = null;
        ProposedAlbumSidecar = null;

        foreach (var vm in tracks)
        {
            vm.ResetEditFields();
            vm.IsEditMode = true;
            vm.OriginalSidecar = null;
            vm.ProposedSidecar = null;
            vm.Fingerprint.Show(TrackFingerprintStatus.None, string.Empty);
        }

        CaptureBaseline(name, artist, year);
        IsActive = true;
    }

    // Treats the edit as saved: the edit fields are reset to the saved values, the baseline moves to them,
    // and nothing is pending any more, so the session reads clean while the editor stays open. The written
    // album sidecar, if there was one, becomes the album sidecar the next edit is measured against.
    public void Rebaseline(string name, string artist, string year, AlbumSidecar? writtenAlbumSidecar)
    {
        StopListening();
        foreach (var vm in tracks)
        {
            vm.ResetEditFields();
            vm.IsEditMode = true;
            vm.ProposedSidecar = null;
        }

        if (writtenAlbumSidecar is not null)
        {
            OriginalAlbumSidecar = writtenAlbumSidecar;
            ProposedAlbumSidecar = null;
        }

        FolderSyncPending = false;
        FolderOutOfSync = false;
        CaptureBaseline(name, artist, year);
    }

    // Moves the track baseline to where the tracks are now, so a move that has already happened (a
    // completed relocation, renamed files) does not read as an unsaved edit. Header edits stay pending.
    public void RebaselineTracks()
    {
        CaptureTrackState();
        RaiseDirtyChanged();
    }

    // Takes a completed relocation onto an album whose editor is open: the moved paths go onto the live album,
    // and the track baseline moves with them, because the just-saved baseline still records the old paths and
    // the move would otherwise read back as a fresh unsaved edit (the exit prompt firing right after a save).
    // Only the track baseline moves, so a genuine pending header edit still reads as dirty, and an update
    // that moved nothing leaves the session alone.
    public void AdoptRelocation(Models.Album album, Models.AlbumSnapshot snapshot)
    {
        var moved = album.IsRelocatedBy(snapshot);
        album.AdoptLocationsFrom(snapshot);
        if (moved)
        {
            RebaselineTracks();
        }
    }

    // Asks for the album folder to be renamed on the next save.
    public void RequestFolderSync() => FolderSyncPending = true;

    // Ends the edit and keeps the rows where they are.
    public void End()
    {
        StopListening();

        OriginalAlbumSidecar = null;
        ProposedAlbumSidecar = null;
        FolderSyncPending = false;
        FolderOutOfSync = false;

        foreach (var vm in tracks)
        {
            vm.IsEditMode = false;
        }

        IsActive = false;
    }

    // Ends the edit without saving. Rows are moved live as they are dragged, so leaving without saving has
    // to put them back where they were captured; otherwise the list keeps an order the album never got.
    // Rows the baseline never saw (a rescan added one mid-edit) have no captured position, so they end up
    // after the ones that do.
    public void Discard()
    {
        StopListening();
        RestoreOriginalOrder();
        End();
    }

    public void RaiseDirtyChanged()
    {
        this.RaisePropertyChanged(nameof(HasUnsavedChanges));
        this.RaisePropertyChanged(nameof(CanSave));
    }

    private void CaptureBaseline(string name, string artist, string year)
    {
        OriginalName = name;
        OriginalArtist = artist;
        OriginalYear = year;
        CaptureTrackState();

        foreach (var vm in tracks)
        {
            SubscribeToTrackEdits(vm);
        }
    }

    private void StopListening()
    {
        _trackEditSubscriptions.Dispose();
        _trackEditSubscriptions = new CompositeDisposable();
    }

    private void CaptureTrackState()
    {
        _originalTrackState = tracks
            .Select(vm => (vm.Track.FilePath, vm.Track.Name, TrackEditFields.AsEditField(vm.Track.Index),
                TrackEditFields.AsEditField(vm.Track.DiscNumber)))
            .ToList();
    }

    private void RestoreOriginalOrder()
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
                    moveTrack(i, restored);
                }

                restored++;
                break;
            }
        }
    }

    private void SubscribeToTrackEdits(TrackViewModel vm)
    {
        // WhenAnyValue emits the current value on subscribe; that is not an edit, so it is skipped.
        ProposeOnEdit(vm, t => t.Edit.Name, (sidecar, name) => sidecar.Title = name);
        ProposeOnEdit(vm, t => t.Edit.Index, (sidecar, index) =>
        {
            if (TrackEditFields.TryParseNumber(index, out var number))
            {
                sidecar.TrackNumber = (uint)number;
            }
        });
        ProposeOnEdit(vm, t => t.Edit.DiscNumber, (sidecar, disc) =>
        {
            if (TrackEditFields.TryParseNumber(disc, out var number))
            {
                sidecar.DiscNumber = (uint)number;
            }
        });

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

    private void ProposeOnEdit(
        TrackViewModel vm,
        System.Linq.Expressions.Expression<Func<TrackViewModel, string>> field,
        Action<TrackSidecar, string> apply)
        => vm.WhenAnyValue(field)
            .Skip(1)
            .Subscribe(value => ProjectToSidecar(vm, sidecar => apply(sidecar, value)))
            .DisposeWith(_trackEditSubscriptions);

    // An edit field changed: mark the session dirty and, when the track has a sidecar, propose a copy of it
    // carrying the edit.
    private void ProjectToSidecar(TrackViewModel vm, Action<TrackSidecar> apply)
    {
        RaiseDirtyChanged();
        var src = vm.ProposedSidecar ?? vm.OriginalSidecar;
        if (src is null)
        {
            return;
        }

        var updated = src.Clone();
        apply(updated);
        vm.ProposedSidecar = updated;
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