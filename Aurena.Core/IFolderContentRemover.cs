// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;

namespace Aurena.Core;

/// <summary>
///     What a collection's folder holds that the collection does not own — another plugin's media (retro
///     tunes sitting beside an album's tracks), or the user's own files. Reported to the delete confirmation
///     so it can warn before anything is destroyed.
/// </summary>
/// <param name="ForeignFileCount">How many files under the folder belong to no-one we asked about.</param>
/// <param name="SampleNames">A handful of their file names, for the warning to name what it found.</param>
public sealed record FolderContentReport(int ForeignFileCount, ImmutableArray<string> SampleNames)
{
    public static readonly FolderContentReport Empty = new(0, []);

    public bool HasForeignContent => ForeignFileCount > 0;
}

/// <summary>
///     Deletes a collection's files from disk without taking anything else with them. The counterpart to
///     <see cref="IFileRemover" />, which removes one path: this one is handed a folder plus the paths the
///     collection owns, and either removes the lot (<see cref="FileDeletionScope.EntireFolder" />) or only
///     what is owned, pruning folders that end up empty. Mechanism only — it is told what is owned, it never
///     works that out, so no domain concept (album, collection) reaches it.
/// </summary>
/// <remarks>
///     Every removal goes through <see cref="IFileRemover" />, so the user's "move deleted files to the
///     Trash" preference is honoured exactly as it is for a single-file delete.
/// </remarks>
public interface IFolderContentRemover
{
    /// <summary>
    ///     Which files under <paramref name="directory" /> are not in <paramref name="ownedPaths" />, ignoring
    ///     OS junk (a macOS <c>.DS_Store</c> is not something to warn a user about). An empty report for a
    ///     folder that does not exist. Owned paths outside the folder are ignored here — they are the
    ///     collection's own (e.g. artwork cached at the pool root), not foreign content.
    /// </summary>
    Task<FolderContentReport> InspectAsync(
        string directory, IReadOnlyCollection<string> ownedPaths, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Removes what <paramref name="scope" /> asks for. Owned paths outside
    ///     <paramref name="directory" /> are removed under either file-deleting scope — they belong to the
    ///     collection wherever they live.
    ///     <para>
    ///         <paramref name="protectedRoot" /> (the media pool's root) is never itself deleted, however the
    ///         folder relates to it: a pool pointed straight at a folder of tunes must survive the deletion of
    ///         the collection it holds.
    ///     </para>
    /// </summary>
    Task RemoveAsync(
        string directory,
        IReadOnlyCollection<string> ownedPaths,
        FileDeletionScope scope,
        string protectedRoot,
        CancellationToken cancellationToken = default);
}
