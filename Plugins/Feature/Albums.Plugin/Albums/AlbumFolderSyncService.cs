// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using Aurena.Core;
using Aurena.Core.TypedIds;
using Aurena.UI.Common;
using Microsoft.Extensions.Logging;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Albums;

internal interface IAlbumFolderSyncService
{
    // Work out which track files need renaming to match their index + title, and which of those
    // are currently locked (in use). The caller decides — via the locked list — whether to proceed
    // before calling ExecuteFilenameSync.
    FilenameSyncPlan PlanFilenameSync(
        IReadOnlyList<Models.AlbumTrack> tracks, IReadOnlyDictionary<MediaPoolId, string> poolLookup);

    // Carry out the plan's renames (skipping locked files), moving each audio file and its sidecar.
    // Returns the new paths for the tracks that moved and any per-file failures to surface.
    FilenameSyncResult ExecuteFilenameSync(FilenameSyncPlan plan);

    // Deletes the folder now, queueing it for retry if it is locked, then prunes any ancestor folders left empty
    // up to the pool root.
    Task DeleteFolderAsync(string path, string poolRoot);
}

internal sealed record FilenameRename(
    TrackId TrackId,
    string CurrentAbsolutePath,
    string TargetAbsolutePath,
    string PoolRoot);

// Locked files are named by absolute path: multi-disc albums routinely hold a same-named file on each disc,
// so a bare file name would let one locked file suppress its namesakes. LockedFileNames is the display form.
internal sealed record FilenameSyncPlan(
    IReadOnlyList<FilenameRename> Renames,
    IReadOnlyList<string> LockedPaths)
{
    public IReadOnlyList<string> LockedFileNames => [.. LockedPaths.Select(p => Path.GetFileName(p))];
}

internal sealed record FilenameSyncResult(
    IReadOnlyDictionary<TrackId, string> NewRelativePaths,
    IReadOnlyList<(string FileName, string Error)> Failures);

internal sealed class AlbumFolderSyncService(
    IPendingFolderDeletes pendingDeletes,
    ILogger<AlbumFolderSyncService> logger) : IAlbumFolderSyncService
{
    public FilenameSyncPlan PlanFilenameSync(
        IReadOnlyList<Models.AlbumTrack> tracks, IReadOnlyDictionary<MediaPoolId, string> poolLookup)
    {
        var renames = ComputeRenames(tracks, poolLookup);
        var locked = renames
            .Where(r => IsFileLocked(r.CurrentAbsolutePath))
            .Select(r => r.CurrentAbsolutePath)
            .ToList();

        return new FilenameSyncPlan(renames, locked);
    }

    public FilenameSyncResult ExecuteFilenameSync(FilenameSyncPlan plan)
    {
        var lockedPaths = plan.LockedPaths.ToHashSet();
        var newRelativePaths = new Dictionary<TrackId, string>();
        var failures = new List<(string FileName, string Error)>();

        foreach (var rename in plan.Renames)
        {
            if (lockedPaths.Contains(rename.CurrentAbsolutePath))
            {
                continue;
            }

            try
            {
                File.Move(rename.CurrentAbsolutePath, rename.TargetAbsolutePath);
            }
            catch (Exception ex)
            {
                failures.Add((Path.GetFileName(rename.CurrentAbsolutePath), FriendlyError.Describe(ex)));
                continue;
            }

            newRelativePaths[rename.TrackId] = FileUtilities.ToRelativePath(rename.PoolRoot, rename.TargetAbsolutePath);
            MoveSidecar(rename.CurrentAbsolutePath, rename.TargetAbsolutePath);
        }

        return new FilenameSyncResult(newRelativePaths, failures);
    }

    public async Task DeleteFolderAsync(string path, string poolRoot)
    {
        await pendingDeletes.AddAsync(path);
        DeleteEmptyAncestors(Path.GetDirectoryName(path), poolRoot);
    }
    // The absolute folder a rename would move the album to ("<base>/artist/album", sanitised,
    // conflict-resolved, where <base> is where the album is filed today — see ResolveArtistParentDirectory),
    // or null when it already matches the current folder. The relocation workflow computes this once at
    // submission and carries it into its nodes; the actual copy is the engine's copy node driven by the
    // album relocate descriptor (§12.2).
    public static string? ComputeNewAlbumDirectory(
        string poolRoot, string oldDirectory, string newArtist, string newAlbumName)
    {
        var baseDir = ResolveArtistParentDirectory(poolRoot, oldDirectory);
        var artistFolder = FileUtilities.SanitizeFileName(newArtist, "Unknown Artist");
        var rawAlbumFolder = FileUtilities.SanitizeFileName(newAlbumName, "Unknown Album");

        // The album's own folder is not a conflict with itself: a rename whose names sanitise back to the
        // current folder (e.g. "A/B" → "A:B", both "A_B") would otherwise be pushed to "…_1" and move the
        // album for nothing.
        var albumFolder = FileUtilities.ResolveNameConflict(
            rawAlbumFolder,
            n => !IsSameDirectory(oldDirectory, Path.Combine(baseDir, artistFolder, n))
                 && Directory.Exists(Path.Combine(baseDir, artistFolder, n)));

        var newDir = Path.Combine(baseDir, artistFolder, albumFolder);
        return IsSameDirectory(oldDirectory, newDir) ? null : newDir;
    }

    // The folder the album's "{artist}/{album}" pair hangs off — its grandparent, clamped to the pool root.
    // An album filed in a sub-folder of the pool (…/Music/Albums/Artist/Album) is renamed *within* that
    // sub-folder rather than hoisted to the pool root. The grandparent is the right anchor because it is the
    // same layout the scanner reads back: TrackScanService takes an album's folder name as the album and its
    // parent's as the artist, whatever sits above them. An album folder sitting directly in the pool root
    // (or outside it) gets its artist folder created at the root.
    internal static string ResolveArtistParentDirectory(string poolRoot, string albumDirectory)
    {
        var rootFull = Normalise(poolRoot);
        var grandparent = Path.GetDirectoryName(Path.GetDirectoryName(Normalise(albumDirectory)));

        return grandparent is not null && IsInsideRoot(grandparent, rootFull) ? grandparent : rootFull;
    }

    // Whether a normalised path sits strictly below the (normalised) pool root.
    private static bool IsInsideRoot(string path, string rootFull)
        => path.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    internal static bool IsSameDirectory(string left, string right)
        => string.Equals(Normalise(left), Normalise(right), StringComparison.OrdinalIgnoreCase);

    private static string Normalise(string path)
        => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    // Moving an album out of its folder can leave the parent (e.g. the artist folder) behind empty when
    // it held only that album — as happens on an artist rename. Walk up removing now-empty directories,
    // stopping at the pool root so we never delete the pool itself or climb above it. A pure album rename
    // keeps the same artist folder, which still holds the renamed album, so it stays non-empty and is
    // correctly left in place.
    private void DeleteEmptyAncestors(string? dir, string poolRoot)
    {
        var rootFull = Normalise(poolRoot);

        while (!string.IsNullOrEmpty(dir))
        {
            var dirFull = Normalise(dir);

            // Never delete the pool root, or anything at or outside it.
            if (!IsInsideRoot(dirFull, rootFull))
            {
                return;
            }

            if (!Directory.Exists(dirFull) || !HoldsOnlyIgnorableFiles(dirFull))
            {
                return;
            }

            try
            {
                // Recursive: we've verified the folder holds only ignorable OS junk (e.g. a macOS
                // .DS_Store), so this removes that junk along with it — a non-recursive delete would throw
                // on the leftover file and leave the orphan behind.
                Directory.Delete(dirFull, true);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to delete empty parent folder after album move: {Path}", dirFull);
                return;
            }

            dir = Path.GetDirectoryName(dirFull);
        }
    }

    // True when the folder has no subdirectories and no files other than OS junk — i.e. it holds nothing
    // of the user's, so pruning it loses no data. Otherwise a macOS .DS_Store (Finder drops one into every
    // folder it opens) leaves every renamed-away artist folder behind.
    private static bool HoldsOnlyIgnorableFiles(string dir)
        => !Directory.EnumerateDirectories(dir).Any()
           && Directory.EnumerateFiles(dir).All(FileTypes.IsOsJunkFile);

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
            // Read access is enough to ask "is anyone else holding this open": FileShare.None refuses if they
            // are. Asking for write would report a read-only file (a NAS pool, say) as in use.
            using var fs = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
            return false;
        }
        catch (IOException)
        {
            return true;
        }
    }

    private static void MoveSidecar(string oldAudioPath, string newAudioPath)
    {
        var oldSidecarPath = SidecarPaths.ForTrack(oldAudioPath);
        if (!File.Exists(oldSidecarPath))
        {
            return;
        }

        try
        {
            File.Move(oldSidecarPath, SidecarPaths.ForTrack(newAudioPath));
        }
        catch
        {
            // sidecar rename is non-fatal — audio file and DB are already correct
        }
    }
}