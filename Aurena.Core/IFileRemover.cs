// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core;

/// <summary>
///     Removes a user-content file or directory from disk, honouring the user's "move deleted files to the
///     Trash" preference (<see cref="Aurena.Core.Configuration.DeletionSettings" />). When the preference is on
///     it hands the path to the OS trash/recycle bin (recoverable); when off it deletes permanently, the
///     historical behaviour. A single seam so the two user-facing delete sites (album files, podcast downloads)
///     don't each branch on the setting or the platform. Consumed by the Albums and Podcast plugins.
/// </summary>
/// <remarks>
///     Only for real library content the user chose to delete. Transient/internal files (workflow part files,
///     caches, temp dirs, database backups) stay on the plain <c>File</c>/<c>Directory</c> APIs — the Trash is
///     for things a user might want back, not plumbing.
/// </remarks>
public interface IFileRemover
{
    /// <summary>
    ///     Removes <paramref name="path" /> whether it is a file or a directory (directories recursively).
    ///     Mirrors the throw-on-failure contract of <c>Directory.Delete</c>: callers that must not surface a
    ///     failed delete wrap it (as the album/podcast sites already do). A path that does not exist is a no-op.
    /// </summary>
    Task RemoveAsync(string path, CancellationToken cancellationToken = default);
}