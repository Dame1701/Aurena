// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.Logging;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Albums;

internal interface IAlbumFolderSyncService
{
    Task<AlbumFolderSyncResult> SyncFolderAsync(
        Models.Album album,
        string newArtist,
        string newAlbumName,
        IProgress<(int Current, string FileName)> progress,
        CancellationToken ct = default);

    // Work out which track files need renaming to match their index + title, and which of those
    // are currently locked (in use). The caller decides — via the locked list — whether to proceed
    // before calling ExecuteFilenameSync.
    FilenameSyncPlan PlanFilenameSync(
        IReadOnlyList<Models.AlbumTrack> tracks, IReadOnlyDictionary<MediaPoolId, string> poolLookup);

    // Carry out the plan's renames (skipping locked files), moving each audio file and its sidecar.
    // Returns the new paths for the tracks that moved and any per-file failures to surface.
    FilenameSyncResult ExecuteFilenameSync(FilenameSyncPlan plan);

    Task QueueFolderDeletionAsync(string path, string poolRoot);
}

internal sealed record AlbumFolderSyncResult(
    bool Moved,
    string? NewDirectory,
    IReadOnlyDictionary<TrackId, string>? NewRelativePaths,
    string? OldDirectory = null,
    string? Error = null);

internal sealed record FilenameRename(
    TrackId TrackId,
    string CurrentAbsolutePath,
    string TargetAbsolutePath,
    string PoolRoot);

internal sealed record FilenameSyncPlan(
    IReadOnlyList<FilenameRename> Renames,
    IReadOnlyList<string> LockedFileNames);

internal sealed record FilenameSyncResult(
    IReadOnlyDictionary<TrackId, string> NewRelativePaths,
    IReadOnlyDictionary<TrackId, string> NewAbsolutePaths,
    IReadOnlyList<(string FileName, string Error)> Failures);

internal sealed class AlbumFolderSyncService(
    IPendingDeletesService pendingDeletes,
    ILogger<AlbumFolderSyncService> logger) : IAlbumFolderSyncService
{
    public async Task<AlbumFolderSyncResult> SyncFolderAsync(
        Models.Album album,
        string newArtist,
        string newAlbumName,
        IProgress<(int Current, string FileName)> progress,
        CancellationToken ct = default)
    {
        if (album.MediaPool is null)
        {
            return new AlbumFolderSyncResult(false, null, null, Error: "Album has no media pool");
        }

        var poolRoot = album.MediaPool.RootPath;
        var oldDir = FileUtilities.ToAbsolutePath(poolRoot, album.DirectoryPath);

        if (!Directory.Exists(oldDir))
        {
            return new AlbumFolderSyncResult(false, null, null, Error: $"Album directory not found: {oldDir}");
        }

        var artistFolder = FileUtilities.SanitizeFileName(newArtist, "Unknown Artist");
        var rawAlbumFolder = FileUtilities.SanitizeFileName(newAlbumName, "Unknown Album");
        var albumFolder = FileUtilities.ResolveNameConflict(
            rawAlbumFolder,
            n => Directory.Exists(Path.Combine(poolRoot, artistFolder, n)));

        var newDir = Path.Combine(poolRoot, artistFolder, albumFolder);

        if (string.Equals(oldDir, newDir, StringComparison.OrdinalIgnoreCase))
        {
            return new AlbumFolderSyncResult(false, null, null);
        }

        var sourceFiles = Directory
            .EnumerateFileSystemEntries(oldDir, "*", SearchOption.AllDirectories)
            .Where(f => !Directory.Exists(f))
            .ToList();

        try
        {
            Directory.CreateDirectory(newDir);

            for (var i = 0; i < sourceFiles.Count; i++)
            {
                ct.ThrowIfCancellationRequested();

                var source = sourceFiles[i];
                var relative = Path.GetRelativePath(oldDir, source);
                var dest = Path.Combine(newDir, relative);

                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(source, dest, true);

                progress.Report((i + 1, Path.GetFileName(source)));
            }
        }
        catch (OperationCanceledException)
        {
            CleanupNewDir(newDir);
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to copy album folder from '{OldDir}' to '{NewDir}'", oldDir, newDir);
            CleanupNewDir(newDir);
            return new AlbumFolderSyncResult(false, null, null, Error: $"Copy failed: {ex.Message}");
        }

        var newRelativePaths = album.Tracks.ToDictionary(
            t => t.Id,
            t =>
            {
                var fileName = Path.GetFileName(t.FilePath);
                return FileUtilities.ToRelativePath(poolRoot, Path.Combine(newDir, fileName));
            });

        return new AlbumFolderSyncResult(true, newDir, newRelativePaths, oldDir);
    }

    public FilenameSyncPlan PlanFilenameSync(
        IReadOnlyList<Models.AlbumTrack> tracks, IReadOnlyDictionary<MediaPoolId, string> poolLookup)
    {
        var renames = ComputeRenames(tracks, poolLookup);
        var locked = renames
            .Where(r => IsFileLocked(r.CurrentAbsolutePath))
            .Select(r => Path.GetFileName(r.CurrentAbsolutePath))
            .ToList();

        return new FilenameSyncPlan(renames, locked);
    }

    public FilenameSyncResult ExecuteFilenameSync(FilenameSyncPlan plan)
    {
        var lockedNames = plan.LockedFileNames.ToHashSet();
        var newRelativePaths = new Dictionary<TrackId, string>();
        var newAbsolutePaths = new Dictionary<TrackId, string>();
        var failures = new List<(string FileName, string Error)>();

        foreach (var rename in plan.Renames)
        {
            if (lockedNames.Contains(Path.GetFileName(rename.CurrentAbsolutePath)))
            {
                continue;
            }

            try
            {
                File.Move(rename.CurrentAbsolutePath, rename.TargetAbsolutePath);
            }
            catch (Exception ex)
            {
                failures.Add((Path.GetFileName(rename.CurrentAbsolutePath), ex.Message));
                continue;
            }

            newRelativePaths[rename.TrackId] = FileUtilities.ToRelativePath(rename.PoolRoot, rename.TargetAbsolutePath);
            newAbsolutePaths[rename.TrackId] = rename.TargetAbsolutePath;
            MoveSidecar(rename.CurrentAbsolutePath, rename.TargetAbsolutePath);
        }

        return new FilenameSyncResult(newRelativePaths, newAbsolutePaths, failures);
    }

    public async Task QueueFolderDeletionAsync(string path, string poolRoot)
    {
        await pendingDeletes.AddAsync(path);
        DeleteEmptyAncestors(Path.GetDirectoryName(path), poolRoot);
    }

    // Moving an album out of its folder can leave the parent (e.g. the artist folder) behind empty when
    // it held only that album — as happens on an artist rename. Walk up removing now-empty directories,
    // stopping at the pool root so we never delete the pool itself or climb above it. A pure album rename
    // keeps the same artist folder, which still holds the renamed album, so it stays non-empty and is
    // correctly left in place.
    private void DeleteEmptyAncestors(string? dir, string poolRoot)
    {
        var rootFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(poolRoot));

        while (!string.IsNullOrEmpty(dir))
        {
            var dirFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir));

            // Never delete the pool root, or anything at or outside it.
            if (string.Equals(dirFull, rootFull, StringComparison.OrdinalIgnoreCase)
                || !dirFull.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (!Directory.Exists(dirFull) || Directory.EnumerateFileSystemEntries(dirFull).Any())
            {
                return;
            }

            try
            {
                Directory.Delete(dirFull);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to delete empty parent folder after album move: {Path}", dirFull);
                return;
            }

            dir = Path.GetDirectoryName(dirFull);
        }
    }

    // Pure: which tracks have a current filename that differs from "{index} {title}.{ext}".
    internal static IReadOnlyList<FilenameRename> ComputeRenames(
        IReadOnlyList<Models.AlbumTrack> tracks, IReadOnlyDictionary<MediaPoolId, string> poolLookup)
    {
        return tracks
            .Where(t => poolLookup.ContainsKey(t.MediaPoolId))
            .Select(t =>
            {
                var root = poolLookup[t.MediaPoolId];
                var absPath = FileUtilities.ToAbsolutePath(root, t.FilePath);
                var ext = Path.GetExtension(t.FilePath);
                var expectedName = FileUtilities.FormatTrackFileName(t.Index, t.Name, ext);
                var expectedPath = Path.Combine(Path.GetDirectoryName(absPath)!, expectedName);
                return new FilenameRename(t.Id, absPath, expectedPath, root);
            })
            .Where(r => !string.Equals(
                r.CurrentAbsolutePath, r.TargetAbsolutePath, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private static bool IsFileLocked(string path)
    {
        try
        {
            using var fs = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch
        {
            return true;
        }
    }

    private static void MoveSidecar(string oldAudioPath, string newAudioPath)
    {
        var oldSidecarPath = Path.Combine(
            Path.GetDirectoryName(oldAudioPath)!,
            FileTypes.MetadataStoreName,
            $"{Path.GetFileName(oldAudioPath)}.json");

        if (!File.Exists(oldSidecarPath))
        {
            return;
        }

        var newSidecarPath = Path.Combine(
            Path.GetDirectoryName(newAudioPath)!,
            FileTypes.MetadataStoreName,
            $"{Path.GetFileName(newAudioPath)}.json");

        try
        {
            File.Move(oldSidecarPath, newSidecarPath);
        }
        catch
        {
            // sidecar rename is non-fatal — audio file and DB are already correct
        }
    }

    private void CleanupNewDir(string newDir)
    {
        try
        {
            if (Directory.Exists(newDir))
            {
                Directory.Delete(newDir, true);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to clean up partially-copied folder: {Path}", newDir);
        }
    }
}