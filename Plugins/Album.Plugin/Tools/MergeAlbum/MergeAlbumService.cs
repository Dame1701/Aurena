// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Models;
using Album.Plugin.Metadata;
using Audora.Core;

namespace Album.Plugin.Tools.MergeAlbum;

public interface IMergeAlbumService
{
    Task<string> MergeAsync(
        string sourceAbsoluteDir,
        IReadOnlyList<string> additionalDirs,
        IReadOnlyList<MergeTrackViewModel> tracks,
        string albumName,
        string artist,
        string year,
        IProgress<MergeProgressReport>? progress = null);
}

internal sealed class MergeAlbumService(ISidecarService sidecarService) : IMergeAlbumService
{
    public async Task<string> MergeAsync(
        string sourceAbsoluteDir,
        IReadOnlyList<string> additionalDirs,
        IReadOnlyList<MergeTrackViewModel> tracks,
        string albumName,
        string artist,
        string year,
        IProgress<MergeProgressReport>? progress = null)
    {
        var parentDir = Path.GetDirectoryName(sourceAbsoluteDir) ?? sourceAbsoluteDir;
        var sourceDirName = Path.GetFileName(sourceAbsoluteDir);
        var newDir = ResolveNewDirectoryPath(parentDir, sourceDirName);
        Directory.CreateDirectory(newDir);

        var newMetaDir = Path.Combine(newDir, FileTypes.MetadataStoreName);
        Directory.CreateDirectory(newMetaDir);

        var totalFiles = tracks.Count;
        var copied = 0;

        foreach (var track in tracks.Where(t => t.IsFromSource))
        {
            var fileName = Path.GetFileName(track.OriginalFilePath);
            File.Copy(track.OriginalFilePath, Path.Combine(newDir, fileName));

            var sidecarSrc = SidecarPathFor(track.OriginalFilePath);
            if (File.Exists(sidecarSrc))
            {
                File.Copy(sidecarSrc, Path.Combine(newMetaDir, $"{fileName}.json"), true);
            }

            progress?.Report(new MergeProgressReport(++copied, totalFiles, fileName));
        }

        foreach (var track in tracks.Where(t => !t.IsFromSource))
        {
            File.Copy(track.OriginalFilePath, Path.Combine(newDir, track.FileName));

            var sidecarSrc = SidecarPathFor(track.OriginalFilePath);
            if (File.Exists(sidecarSrc))
            {
                File.Copy(sidecarSrc, Path.Combine(newMetaDir, $"{track.FileName}.json"), true);
            }

            progress?.Report(new MergeProgressReport(++copied, totalFiles, track.FileName));
        }

        CopyArtwork(sourceAbsoluteDir, additionalDirs, newDir);

        var albumSidecar = await sidecarService.ReadAlbumAsync(sourceAbsoluteDir) ?? new AlbumSidecar();
        albumSidecar.ReleaseName = albumName;
        albumSidecar.ArtistName = artist;
        albumSidecar.ReleaseDate = year;
        albumSidecar.TotalTracks = tracks.Count;
        await sidecarService.WriteAlbumAsync(newDir, albumSidecar);

        foreach (var track in tracks)
        {
            var newFileName = track.IsFromSource ? Path.GetFileName(track.OriginalFilePath) : track.FileName;
            var newTrackPath = Path.Combine(newDir, newFileName);

            var existing = await sidecarService.ReadAsync(newTrackPath) ?? new TrackSidecar();
            existing.TrackNumber = (uint)(track.TrackNumber ?? 0);
            existing.DiscNumber = (uint)(track.DiscNumber ?? 1);
            existing.Title = track.TrackName;
            await sidecarService.WriteAsync(newTrackPath, existing);
        }

        return newDir;
    }

    private static string ResolveNewDirectoryPath(string parentDir, string sourceDirName)
    {
        var candidate = Path.Combine(parentDir, $"{sourceDirName}_merged");
        if (!Directory.Exists(candidate))
        {
            return candidate;
        }

        for (var i = 1;; i++)
        {
            candidate = Path.Combine(parentDir, $"{sourceDirName}_merged_{i}");
            if (!Directory.Exists(candidate))
            {
                return candidate;
            }
        }
    }

    private static string SidecarPathFor(string filePath)
    {
        var dir = Path.GetDirectoryName(filePath) ?? string.Empty;
        var filename = Path.GetFileName(filePath);
        return Path.Combine(dir, FileTypes.MetadataStoreName, $"{filename}.json");
    }

    private static void CopyArtwork(string sourceDir, IReadOnlyList<string> additionalDirs, string newDir)
    {
        var destArtwork = FileTypes.CreateArtworkFilename(newDir);

        var sourceArtwork = FileTypes.CreateArtworkFilename(sourceDir);
        if (File.Exists(sourceArtwork))
        {
            File.Copy(sourceArtwork, destArtwork);
            return;
        }

        foreach (var dir in additionalDirs)
        {
            var artwork = FileTypes.CreateArtworkFilename(dir);
            if (File.Exists(artwork))
            {
                File.Copy(artwork, destArtwork);
                return;
            }
        }
    }
}
