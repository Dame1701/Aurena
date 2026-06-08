// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace Podcast.Plugin.Files;

// NOTE: deliberately podcast-agnostic. This is destined to be lifted into Audora.Core
// (or Audora.Services) as the single robust file-relocation primitive shared by album
// merge/rename and future export tools. Keep it free of podcast types so the extraction
// is a file move + namespace change.

public enum FileConflictPolicy
{
    Overwrite,
    Skip,
    Fail,
}

public sealed record FileCopyOptions
{
    // When true the source directory is deleted after a fully successful copy (move semantics).
    public bool DeleteSourceOnSuccess { get; init; }

    public FileConflictPolicy OnConflict { get; init; } = FileConflictPolicy.Overwrite;
}

public readonly record struct FileCopyProgress(int FilesCompleted, int TotalFiles, string CurrentFile);

public sealed record FileCopyResult(
    bool Success,
    int FilesCopied,
    IReadOnlyList<string> CopiedRelativePaths,
    string? Error = null)
{
    public static FileCopyResult Empty { get; } = new(true, 0, []);
}

public interface IFileCopyService
{
    // Recursively copies (or moves) every file under sourceDir into destDir, preserving the
    // sub-directory structure. On any failure or cancellation the destination is rolled back
    // to the state it was in before the call. Returns Empty when sourceDir has no files.
    Task<FileCopyResult> CopyDirectoryAsync(
        string sourceDir,
        string destDir,
        FileCopyOptions options,
        IProgress<FileCopyProgress>? progress = null,
        CancellationToken cancellationToken = default);
}

internal sealed class FileCopyService(ILogger<FileCopyService> logger) : IFileCopyService
{
    public async Task<FileCopyResult> CopyDirectoryAsync(
        string sourceDir,
        string destDir,
        FileCopyOptions options,
        IProgress<FileCopyProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(sourceDir))
        {
            return FileCopyResult.Empty;
        }

        var sourceFiles = Directory
            .EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories)
            .ToList();

        if (sourceFiles.Count == 0)
        {
            return FileCopyResult.Empty;
        }

        var destExistedBefore = Directory.Exists(destDir);
        var copied = new List<string>(sourceFiles.Count);

        try
        {
            Directory.CreateDirectory(destDir);

            for (var i = 0; i < sourceFiles.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var source = sourceFiles[i];
                var relative = Path.GetRelativePath(sourceDir, source);
                var dest = Path.Combine(destDir, relative);

                if (File.Exists(dest))
                {
                    switch (options.OnConflict)
                    {
                        case FileConflictPolicy.Skip:
                            progress?.Report(new FileCopyProgress(i + 1, sourceFiles.Count, relative));
                            continue;
                        case FileConflictPolicy.Fail:
                            throw new IOException($"Destination file already exists: {dest}");
                    }
                }

                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                CopyAndVerify(source, dest);
                copied.Add(relative);

                progress?.Report(new FileCopyProgress(i + 1, sourceFiles.Count, relative));
            }
        }
        catch (OperationCanceledException)
        {
            Rollback(destDir, destExistedBefore, copied);
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "[FileCopy] Failed copying '{Source}' to '{Dest}'", sourceDir, destDir);
            Rollback(destDir, destExistedBefore, copied);
            return new FileCopyResult(false, 0, [], $"Copy failed: {ex.Message}");
        }

        if (options.DeleteSourceOnSuccess)
        {
            TryDeleteSource(sourceDir);
        }

        return new FileCopyResult(true, copied.Count, copied);
    }

    private static void CopyAndVerify(string source, string dest)
    {
        File.Copy(source, dest, overwrite: true);

        var sourceLength = new FileInfo(source).Length;
        var destLength = new FileInfo(dest).Length;
        if (sourceLength != destLength)
        {
            throw new IOException(
                $"Verification failed for '{dest}': expected {sourceLength} bytes but wrote {destLength}.");
        }
    }

    // Undo a partial copy. If we created the destination root, remove it wholesale; otherwise
    // delete only the files we wrote so any pre-existing content is left intact.
    private void Rollback(string destDir, bool destExistedBefore, IReadOnlyList<string> copied)
    {
        try
        {
            if (!destExistedBefore)
            {
                if (Directory.Exists(destDir))
                {
                    Directory.Delete(destDir, recursive: true);
                }

                return;
            }

            foreach (var relative in copied)
            {
                var path = Path.Combine(destDir, relative);
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "[FileCopy] Rollback of '{Dest}' was incomplete", destDir);
        }
    }

    private void TryDeleteSource(string sourceDir)
    {
        try
        {
            Directory.Delete(sourceDir, recursive: true);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "[FileCopy] Move succeeded but source '{Source}' could not be deleted", sourceDir);
        }
    }
}
