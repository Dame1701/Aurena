// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.MediaScan;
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

    // Mirrors a completed folder move onto the in-memory model: re-points each moved track to its new
    // pool-relative path and updates the album's directory. The editor and the grid share this album
    // instance, so applying it here keeps both resolving the new location (e.g. for "Locate in file
    // system") and lets the post-save sidecar reload read the moved files. The coordinator owns the
    // disk/DB truth and reports the new paths; this is the single place that writes them back to memory.
    internal static void ApplyMovedPaths(
        Models.Album album,
        IReadOnlyDictionary<TrackId, string> newRelativePaths,
        string? newDirectoryPath)
    {
        foreach (var track in album.Tracks)
        {
            if (newRelativePaths.TryGetValue(track.Id, out var rel))
            {
                track.FilePath = rel;
            }
        }

        if (newDirectoryPath is not null)
        {
            album.DirectoryPath = newDirectoryPath;
        }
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