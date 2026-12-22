// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MediaLibrary;
using Aurena.Core.Models;

namespace Aurena.Infrastructure.Data.Services;

/// <summary>
///     The default <see cref="IPoolStorage" />: pools live on the local filesystem (a chosen folder, or a
///     network share the mounter has already attached at a filesystem path). Enumeration is a straight
///     pass-through to <see cref="Directory" />; the scanner keeps its own fault-tolerant wrapper around
///     these calls, so this stays a thin, un-catching seam.
/// </summary>
internal sealed class FileSystemPoolStorage : IPoolStorage
{
    // A pool whose RootPath resolves on disk is online — for a network pool that means the mounter has it
    // mounted. When it doesn't resolve, the kind decides: a network pool is merely Offline (not mounted right
    // now; preserved, scan deferred), while a Local Folder pointing nowhere is genuinely Invalid.
    public PoolReachability ProbeReachability(MediaPool pool)
        => Directory.Exists(pool.RootPath)
            ? PoolReachability.Online
            : pool.Kind == PoolKind.LocalFolder
                ? PoolReachability.Invalid
                : PoolReachability.Offline;

    public string[] EnumerateFiles(string directory)
        => Directory.GetFiles(directory);

    public string[] EnumerateDirectories(string directory)
        => Directory.GetDirectories(directory);
}