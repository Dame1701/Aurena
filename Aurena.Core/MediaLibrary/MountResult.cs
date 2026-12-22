// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.MediaLibrary;

/// <summary>
///     The outcome of an <see cref="IShareMounter.MountAsync" /> — either the mount point the share is now
///     reachable at, or the reason it couldn't be mounted. A failure isn't fatal: the pool simply stays
///     offline (preserved, scan deferred) until the next attempt.
/// </summary>
public sealed record MountResult
{
    public required bool Success { get; init; }

    // The filesystem path the share is mounted at, when Success. This becomes the pool's runtime RootPath.
    public string? MountPoint { get; init; }

    // A human-readable reason, when the mount failed — surfaced to the user (e.g. the editor's Test button).
    public string? Error { get; init; }

    public static MountResult Mounted(string mountPoint) => new()
    {
        Success = true,
        MountPoint = mountPoint
    };

    public static MountResult Failed(string error) => new()
    {
        Success = false,
        Error = error
    };
}