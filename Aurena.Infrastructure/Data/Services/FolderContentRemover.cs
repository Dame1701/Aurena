// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core;
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure.Data.Services;

/// <summary>
///     The <see cref="IFolderContentRemover" /> seam. Deleting a collection used to remove its whole folder,
///     which destroyed anything else living in it — retro tunes beside an album's tracks, the user's own
///     scans and notes — and left the other plugin's library rows pointing at files that had gone. This
///     removes only what the caller declares owned unless the user explicitly asked for the whole folder,
///     then prunes the folders left holding nothing.
/// </summary>
internal sealed class FolderContentRemover(IFileRemover fileRemover, ILogger<FolderContentRemover> logger)
    : IFolderContentRemover
{
    // Enough names to make the warning concrete without turning it into a file listing.
    private const int SampleLimit = 3;

    public Task<FolderContentReport> InspectAsync(
        string directory, IReadOnlyCollection<string> ownedPaths, CancellationToken cancellationToken = default)
        // Off the caller's thread: this walks a whole folder tree and the album/collection menus call it
        // on the UI thread, where a large folder on a slow (or network-mounted) pool would stall the frame.
        => Task.Run(() => Inspect(directory, ownedPaths, cancellationToken), cancellationToken);

    public async Task RemoveAsync(
        string directory,
        IReadOnlyCollection<string> ownedPaths,
        FileDeletionScope scope,
        string protectedRoot,
        CancellationToken cancellationToken = default)
    {
        if (scope == FileDeletionScope.None)
        {
            return;
        }

        var directoryFull = Normalise(directory);
        var owned = NormaliseAll(ownedPaths);

        // Everything owned goes under either scope, wherever it sits: content outside the folder (artwork
        // cached at the pool root) would otherwise survive even a whole-folder delete, and content inside it
        // still has to go when that delete is declined for the pool root below.
        foreach (var path in owned)
        {
            await RemoveIfPresentAsync(path, cancellationToken);
        }

        if (scope == FileDeletionScope.EntireFolder)
        {
            await RemoveWholeFolderAsync(directoryFull, protectedRoot, cancellationToken);
            return;
        }

        PruneEmptiedFolders(directoryFull, owned, protectedRoot);
    }

    private static FolderContentReport Inspect(
        string directory, IReadOnlyCollection<string> ownedPaths, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(directory))
        {
            return FolderContentReport.Empty;
        }

        var owned = NormaliseAll(ownedPaths);
        var count = 0;
        var samples = ImmutableArray.CreateBuilder<string>();

        foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();

            // OS droppings are nobody's content: warning about a .DS_Store would fire on almost every folder
            // a Mac user has opened, and the prune below removes them along with the folder anyway.
            if (FileTypes.IsOsJunkFile(file) || owned.Contains(Normalise(file)))
            {
                continue;
            }

            count++;
            if (samples.Count < SampleLimit)
            {
                samples.Add(Path.GetFileName(file));
            }
        }

        return count == 0 ? FolderContentReport.Empty : new FolderContentReport(count, samples.ToImmutable());
    }

    /// <summary>
    ///     Takes the folder and everything in it. Refuses when the folder is the media pool's own root — a pool
    ///     pointed straight at a folder of tunes — where "the whole folder" would mean the entire library pool,
    ///     including other collections and the shared artwork store. Nobody deleting one collection means that,
    ///     so the root keeps its other occupants and only the owned files (already removed) go.
    /// </summary>
    private async Task RemoveWholeFolderAsync(
        string directoryFull, string protectedRoot, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(directoryFull))
        {
            return;
        }

        if (!IsStrictlyInside(directoryFull, Normalise(protectedRoot)))
        {
            logger.LogWarning(
                "Whole-folder delete declined for '{Path}': it is the media pool root", directoryFull);
            return;
        }

        await RemoveIfPresentAsync(directoryFull, cancellationToken);
    }

    private async Task RemoveIfPresentAsync(string path, CancellationToken cancellationToken)
    {
        // A caller's owned set is derived from library rows, which can name a file a previous delete (or the
        // user) already removed. IFileRemover no-ops on a missing path; the existence check is only to keep
        // that out of the trash service on the way past.
        if (File.Exists(path) || Directory.Exists(path))
        {
            await fileRemover.RemoveAsync(path, cancellationToken);
        }
    }

    /// <summary>
    ///     Removes the folders our own removal has just emptied — the folders that held an owned file, and
    ///     their parents up to <paramref name="directoryFull" /> itself — deepest first, so a folder emptied by
    ///     its children's removal goes with them. The metadata sub-folder beside a set of tracks goes this way
    ///     once its sidecars have; a folder still holding a foreign file stays, and keeps its parents with it.
    ///     Folders we never touched are left alone however empty they were to begin with.
    /// </summary>
    private void PruneEmptiedFolders(string directoryFull, HashSet<string> owned, string protectedRoot)
    {
        var rootFull = Normalise(protectedRoot);

        foreach (var folder in EmptiedCandidates(directoryFull, owned).OrderByDescending(d => d.Length))
        {
            if (!IsStrictlyInside(folder, rootFull) || !HoldsOnlyIgnorableFiles(folder))
            {
                continue;
            }

            try
            {
                // Recursive: the folder holds only OS junk, so this takes that junk with it — a
                // non-recursive delete would throw on the leftover and leave the empty folder behind.
                // Deliberately not via IFileRemover: OS droppings are not content to put in the user's trash.
                Directory.Delete(folder, true);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not remove the emptied folder '{Path}'", folder);
            }
        }
    }

    // Every folder an owned path sat in, plus its parents up to and including the collection's own folder.
    private static HashSet<string> EmptiedCandidates(string directoryFull, HashSet<string> owned)
    {
        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { directoryFull };

        foreach (var path in owned.Where(p => IsStrictlyInside(p, directoryFull)))
        {
            for (var folder = Path.GetDirectoryName(path);
                 folder is not null && IsStrictlyInside(Normalise(folder), directoryFull);
                 folder = Path.GetDirectoryName(folder))
            {
                candidates.Add(Normalise(folder));
            }
        }

        return candidates;
    }

    // True when the folder holds no sub-folders and no files but OS junk — nothing of the user's, so
    // pruning it loses nothing. Mirrors AlbumFolderSyncService's test for an orphaned parent folder.
    private static bool HoldsOnlyIgnorableFiles(string directory)
        => Directory.Exists(directory)
           && !Directory.EnumerateDirectories(directory).Any()
           && Directory.EnumerateFiles(directory).All(FileTypes.IsOsJunkFile);

    private static string Normalise(string path)
        => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static HashSet<string> NormaliseAll(IReadOnlyCollection<string> paths)
        => paths.Select(Normalise).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static bool IsStrictlyInside(string path, string folderFull)
        => path.StartsWith(folderFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
