// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Albums.Plugin.Metadata;
using Aurena.Core;
using Aurena.Core.Models;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tracks;

// The metadata editor's disk-state access, shared by the load path (entering edit mode) and the save
// path (the post-save reload). Reads each track's saved sidecar + fingerprint badge, the album sidecar,
// and answers whether the album's folder is out of step — pulled out so both callers share one implementation rather than
// each holding the media-pool/sidecar/fingerprint trio and duplicating the load.
internal sealed class EditorStateLoader(
    IMediaPoolService mediaPoolService,
    ISidecarService sidecarService,
    ITrackFingerprintCoordinator fingerprintCoordinator)
{
    // The album sidecar stored beside the first track that is in a media pool, or null when there is none.
    public async Task<AlbumSidecar?> LoadAlbumSidecarAsync(IReadOnlyList<TrackViewModel> tracks)
    {
        var firstPooled = tracks.FirstOrDefault(vm => mediaPoolService.GetById(vm.Track.MediaPoolId) is not null);
        if (firstPooled is null)
        {
            return null;
        }

        var absPath = mediaPoolService.Resolve(firstPooled.Track.MediaPoolId, firstPooled.Track.FilePath);
        var albumDir = Path.GetDirectoryName(absPath);
        return albumDir is null ? null : await sidecarService.ReadAlbumAsync(albumDir);
    }

    // Whether the album's folder no longer matches its metadata, so the view can offer a one-click sync.
    public bool IsFolderOutOfSync(TrackCollection collection)
    {
        if (collection is not Models.Album { MediaPool: not null } album)
        {
            return false;
        }

        var poolRoot = album.MediaPool.RootPath;
        var artistFolder = FileUtilities.SanitizeFileName(album.Artist, "Unknown Artist");
        var albumFolder = FileUtilities.SanitizeFileName(album.Name, "Unknown Album");
        var actualDir = FileUtilities.ToAbsolutePath(poolRoot, album.DirectoryPath);

        // Compared against where a rename would put the album, which is inside whatever sub-folder of
        // the pool it is filed in today — not the pool root. Otherwise every album kept in a sub-folder
        // reads as out of sync, and accepting the offered sync hoists it out of that sub-folder.
        var expectedDir = Path.Combine(
            AlbumFolderSyncService.ResolveArtistParentDirectory(poolRoot, actualDir),
            artistFolder,
            albumFolder);
        return !string.IsNullOrEmpty(album.DirectoryPath)
               && !string.Equals(actualDir, expectedDir, StringComparison.OrdinalIgnoreCase);
    }

    // Loads a track's saved sidecar and restores its fingerprint badge/tooltip from the current
    // confidence threshold, so a prior MusicBrainz match shows again on every edit-mode entry and
    // reflects any change to the minimum-confidence setting.
    public async Task LoadTrackStatusAsync(TrackViewModel vm)
    {
        if (mediaPoolService.GetById(vm.Track.MediaPoolId) is null)
        {
            return;
        }

        var sidecar = await sidecarService.ReadAsync(
            mediaPoolService.Resolve(vm.Track.MediaPoolId, vm.Track.FilePath));
        vm.OriginalSidecar = sidecar;
        var (status, tooltip) = fingerprintCoordinator.DescribePersistedMatch(sidecar);
        vm.Fingerprint.Show(status, tooltip);
    }
}
