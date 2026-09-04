// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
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
// and resolves the album's folder — pulled out so both callers share one implementation rather than
// each holding the media-pool/sidecar/fingerprint trio and duplicating the load.
internal sealed class EditorStateLoader(
    IMediaPoolService mediaPoolService,
    ISidecarService sidecarService,
    ITrackFingerprintCoordinator fingerprintCoordinator)
{
    // Loads the saved persistence state for editing: each track's sidecar (with its fingerprint badge)
    // and the album sidecar. Returns whether the album's folder no longer matches its metadata, so the
    // view can offer a one-click sync.
    public async Task<bool> LoadSavedStateAsync(
        IReadOnlyList<TrackViewModel> tracks, TrackCollection collection, TrackEditSession session)
    {
        await Task.WhenAll(tracks.Select(LoadTrackStatusAsync));

        var firstPooled = tracks.FirstOrDefault(vm => mediaPoolService.GetById(vm.Track.MediaPoolId) is not null);
        if (firstPooled is not null)
        {
            var absPath = mediaPoolService.Resolve(firstPooled.Track.MediaPoolId, firstPooled.Track.FilePath);
            var albumDir = Path.GetDirectoryName(absPath);
            if (albumDir is not null)
            {
                session.OriginalAlbumSidecar = await sidecarService.ReadAlbumAsync(albumDir);
            }
        }

        if (collection is Models.Album album && album.MediaPool is not null)
        {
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

        return false;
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
        (vm.FingerprintStatus, vm.FingerprintTooltip) = fingerprintCoordinator.DescribePersistedMatch(sidecar);
    }

    // The album's current folder as an absolute path, or null when it cannot be resolved.
    public string? ResolveAlbumDir(Models.Album album)
        => mediaPoolService.Resolve(album.MediaPoolId, album.DirectoryPath) is { Length: > 0 } dir ? dir : null;
}