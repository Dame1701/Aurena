// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.MediaScan;
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Tracks;

// The deterministic, UI-free transforms behind the metadata editor's save and fingerprint workflows.
// Pulled out of AlbumMetadataEditorViewModel so the parsing/mapping rules can be unit-tested directly,
// leaving the view model to own only the dialogs, dispatcher and orchestration.
internal static class AlbumEditOperations
{
    // Builds the persisted snapshot list from each track's current edit fields, applying the same
    // parse-or-fall-back rules the save uses for disc/track numbers.
    internal static IReadOnlyList<TrackSaveSnapshot> BuildSnapshots(IEnumerable<TrackViewModel> tracks)
    {
        return tracks.Select(vm => new TrackSaveSnapshot(
            vm.Track.Id,
            vm.Track.MediaPoolId,
            vm.Track.FilePath,
            int.TryParse(vm.EditDiscNumber, out var disc) && disc >= 1 ? disc : vm.Track.DiscNumber,
            vm.EditName,
            vm.EditIndex,
            vm.ProposedSidecar ?? vm.OriginalSidecar)).ToList();
    }

    // Mirrors the edited values onto the in-memory collection and track models so the view reflects the
    // save immediately, and stamps each track's resolved recording id for the view-mode badge.
    internal static void ApplyToInMemoryModel(
        TrackCollection collection,
        IReadOnlyList<TrackViewModel> tracks,
        string name,
        string artist,
        uint year)
    {
        collection.Name = name;
        if (collection is Models.Album album)
        {
            album.Artist = artist;
            album.Year = year;
        }

        foreach (var vm in tracks)
        {
            vm.Track.Name = vm.EditName;
            if (int.TryParse(vm.EditIndex, out var idx))
            {
                vm.Track.Index = idx;
            }

            if (int.TryParse(vm.EditDiscNumber, out var disc) && disc >= 1)
            {
                vm.Track.DiscNumber = disc;
            }

            vm.ApplyMbRecordingId((vm.ProposedSidecar ?? vm.OriginalSidecar)?.MbRecordingId);
        }
    }

    // Mirrors a relocation's committed on-disk locations from a fresh snapshot onto the live in-memory
    // album, in place. A rename moves the album's folder and every track file to a new folder (and deletes
    // the old one), so an open track list still holding the pre-move Album would otherwise resolve its
    // tracks — and its own folder, for a subsequent move — to paths that no longer exist. Matching by
    // TrackId and mutating the existing Album/AlbumTrack instances (rather than swapping in the snapshot)
    // keeps the live collection, its track view models and any in-flight playback intact; only the relative
    // paths, invalidated by the move, change. A metadata-only update carries identical paths, so this is a
    // no-op there.
    internal static bool MirrorRelocation(Models.Album album, Models.AlbumSnapshot snapshot)
    {
        var changed = album.DirectoryPath != snapshot.DirectoryPath;
        album.DirectoryPath = snapshot.DirectoryPath;

        var liveById = album.Tracks.ToDictionary(t => t.Id);
        foreach (var track in snapshot.OrderedTracks)
        {
            if (track is IFileTrack file && liveById.TryGetValue(track.Id, out var live))
            {
                changed |= live.FilePath != file.FilePath || live.MediaPoolId != file.MediaPoolId;
                live.FilePath = file.FilePath;
                live.MediaPoolId = file.MediaPoolId;
            }
        }

        return changed;
    }

    // Adopts a completed relocation onto an album whose editor is open: mirrors the moved paths (above),
    // then re-baselines the edit session so the move — which the just-saved baseline still records at the
    // old paths — doesn't read back as a fresh unsaved change. Returns whether anything moved.
    internal static bool AdoptRelocation(
        Models.Album album, Models.AlbumSnapshot snapshot, TrackEditSession session)
    {
        if (!MirrorRelocation(album, snapshot))
        {
            return false;
        }

        // The just-saved baseline still records the tracks at their old paths, so the move would otherwise
        // read back as an unsaved edit (the exit prompt firing right after a save). Re-baseline to the
        // moved paths; this touches only the track baseline, so a genuine pending header edit
        // (EditCollectionName/Artist/Year) still reads as dirty.
        session.RecaptureTrackState();
        session.RaiseDirtyChanged();
        return true;
    }

    // Builds coordinator inputs from the scan results, keeping only tracks that matched a recording and
    // preserving the scan order so disc/track resolution stays stable.
    internal static IReadOnlyList<FingerprintTrackInput> BuildScanInputs(
        IReadOnlyList<(TrackViewModel Vm, string AbsPath)> trackPaths,
        IReadOnlyDictionary<string, FileScanResult> results)
    {
        return trackPaths
            .Where(tp => results.TryGetValue(tp.AbsPath, out var r) && r.Recording is not null)
            .Select(tp => new FingerprintTrackInput(
                tp.AbsPath, results[tp.AbsPath].Recording!, tp.Vm.EditIndex, tp.Vm.Track.DiscNumber))
            .ToList();
    }

    // Applies a resolved fingerprint outcome to the edit session (album fields, only when a release was
    // chosen) and the matched track view models, keyed back by absolute path.
    internal static void ApplyFingerprintOutcome(
        FingerprintOutcome outcome,
        TrackEditSession session,
        IReadOnlyDictionary<string, TrackViewModel> pathToVm)
    {
        if (outcome.CollectionName is not null)
        {
            session.EditCollectionName = outcome.CollectionName;
        }

        if (outcome.CollectionArtist is not null)
        {
            session.EditCollectionArtist = outcome.CollectionArtist;
        }

        if (outcome.CollectionYear is not null)
        {
            session.EditCollectionYear = outcome.CollectionYear;
        }

        if (outcome.AlbumSidecar is not null)
        {
            session.ProposedAlbumSidecar = outcome.AlbumSidecar;
        }

        foreach (var trackOutcome in outcome.Tracks)
        {
            if (!pathToVm.TryGetValue(trackOutcome.Key, out var vm))
            {
                continue;
            }

            vm.ChosenRelease = trackOutcome.ChosenRelease;
            vm.EditName = trackOutcome.Name;
            vm.ProposedSidecar = trackOutcome.ProposedSidecar;
        }
    }
}