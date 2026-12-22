// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;

namespace Aurena.Core.MediaLibrary;

/// <summary>
///     The filesystem operations the media scan performs, behind a single seam at the pool boundary. Moving
///     the scattered <see cref="System.IO.Directory" /> calls behind this interface is what makes offline
///     behaviour and (later) network access testable with a fake, and gives NAS support one place to
///     probe reachability rather than scattering <c>Directory.Exists</c> checks that can't tell an offline
///     share from a deleted folder.
/// </summary>
/// <remarks>
///     Enumeration is a thin pass-through over the filesystem for the local implementation — a mounted
///     network share is just a filesystem path once the mounter has attached it, so the scanner never has
///     to know a pool is remote. Only <see cref="ProbeReachability" /> encodes the offline/invalid nuance.
/// </remarks>
public interface IPoolStorage
{
    /// <summary>Whether <paramref name="pool" /> can be walked right now — the offline-vs-invalid decision.</summary>
    PoolReachability ProbeReachability(MediaPool pool);

    /// <summary>The files directly within <paramref name="directory" /> (no recursion).</summary>
    string[] EnumerateFiles(string directory);

    /// <summary>The immediate sub-directories of <paramref name="directory" /> (no recursion).</summary>
    string[] EnumerateDirectories(string directory);
}