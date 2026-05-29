// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.TypedIds;
using Microsoft.Extensions.Logging;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Albums;

public interface IAlbumFolderSyncService
{
    Task<AlbumFolderSyncResult> SyncFolderAsync(
        Models.Album album,
        string newArtist,
        string newAlbumName,
        IProgress<(int Current, string FileName)> progress,
        CancellationToken ct = default);

    Task QueueFolderDeletionAsync(string path);
}

public sealed record AlbumFolderSyncResult(
    bool Moved,
    string? NewDirectory,
    IReadOnlyDictionary<TrackId, string>? NewRelativePaths,
    string? OldDirectory = null,
    string? Error = null);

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
                File.Copy(source, dest, overwrite: true);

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

        return new AlbumFolderSyncResult(true, newDir, newRelativePaths, OldDirectory: oldDir);
    }

    public Task QueueFolderDeletionAsync(string path) => pendingDeletes.AddAsync(path);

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
