// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.MediaLibrary;

/// <summary>
///     Mounts and unmounts a network media pool's share, using credentials from the OS secret store. Platform-
///     selected like <c>IDiscService</c>: a per-OS implementation where one exists, a null implementation
///     (reports "unsupported" rather than throwing) elsewhere, so no caller has to branch on platform. The
///     mount point a pool ends up at is transient — never its identity — so it's returned per-mount rather
///     than persisted.
/// </summary>
public interface IShareMounter
{
    Task<MountResult> MountAsync(PoolMountDescriptor descriptor, CancellationToken cancellationToken = default);

    Task UnmountAsync(string mountPoint, CancellationToken cancellationToken = default);
}