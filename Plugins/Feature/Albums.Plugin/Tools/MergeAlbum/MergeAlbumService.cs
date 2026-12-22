// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using Aurena.Core;

namespace Albums.Plugin.Tools.MergeAlbum;

internal interface IMergeAlbumService
{
    Task<string> MergeAsync(MergeRequest request, IProgress<MergeProgressReport>? progress = null);
}

internal sealed class MergeAlbumService(ISidecarService sidecarService) : IMergeAlbumService
{
    public async Task<string> MergeAsync(MergeRequest request, IProgress<MergeProgressReport>? progress = null)
    {
        var sourceAbsoluteDir = request.SourceDirectory;
        var parentDir = Path.GetDirectoryName(sourceAbsoluteDir) ?? sourceAbsoluteDir;
        var sourceDirName = Path.GetFileName(sourceAbsoluteDir);

        // Build everything into a hidden staging dir in the same parent (same volume, so the
        // final publish is an atomic rename). On any failure the staging dir is removed, leaving
        // no partial _merged album behind; the originals are only ever read from.
        var stagingDir = Path.Combine(parentDir, $".{sourceDirName}_merge_tmp_{Guid.NewGuid():N}");

        try
        {
            await BuildMergedDirectoryAsync(stagingDir, request, progress);

            var finalDir = ResolveNewDirectoryPath(parentDir, sourceDirName);
            Directory.Move(stagingDir, finalDir);
            return finalDir;
        }
        catch
        {
            TryDeleteDirectory(stagingDir);
            throw;
        }
    }

    private async Task BuildMergedDirectoryAsync(
        string targetDir, MergeRequest request, IProgress<MergeProgressReport>? progress)
    {
        Directory.CreateDirectory(targetDir);

        var metaDir = SidecarPaths.StoreIn(targetDir);
        Directory.CreateDirectory(metaDir);

        var copied = 0;
        foreach (var track in request.Tracks)
        {
            File.Copy(track.OriginalFilePath, Path.Combine(targetDir, track.TargetFileName));

            var sidecarSrc = SidecarPaths.ForTrack(track.OriginalFilePath);
            if (File.Exists(sidecarSrc))
            {
                File.Copy(sidecarSrc, Path.Combine(metaDir, $"{track.TargetFileName}.json"), true);
            }

            progress?.Report(new MergeProgressReport(++copied, request.Tracks.Count, track.TargetFileName));
        }

        CopyArtwork(request.SourceDirectory, request.AdditionalDirectories, targetDir);

        var albumSidecar = await sidecarService.ReadAlbumAsync(request.SourceDirectory) ?? new AlbumSidecar();
        albumSidecar.ReleaseName = request.AlbumName;
        albumSidecar.ArtistName = request.Artist;
        albumSidecar.ReleaseDate = request.Year;
        albumSidecar.TotalTracks = request.Tracks.Count;
        await sidecarService.WriteAlbumAsync(targetDir, albumSidecar);

        foreach (var track in request.Tracks)
        {
            var newTrackPath = Path.Combine(targetDir, track.TargetFileName);

            var existing = await sidecarService.ReadAsync(newTrackPath) ?? new TrackSidecar();
            existing.TrackNumber = track.TrackNumber;
            existing.DiscNumber = track.DiscNumber;
            existing.Title = track.TrackName;
            await sidecarService.WriteAsync(newTrackPath, existing);
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, true);
            }
        }
        catch
        {
            // Best-effort cleanup; a leftover hidden temp dir is harmless.
        }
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