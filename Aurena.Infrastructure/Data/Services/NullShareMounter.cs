// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MediaLibrary;

namespace Aurena.Infrastructure.Data.Services;

/// <summary>
///     The <see cref="IShareMounter" /> for platforms without a mounting implementation yet. It reports a
///     clean failure rather than throwing, so a network pool simply stays offline (preserved, scan deferred)
///     instead of crashing startup — no caller has to branch on platform.
/// </summary>
internal sealed class NullShareMounter : IShareMounter
{
    public Task<MountResult> MountAsync(PoolMountDescriptor descriptor, CancellationToken cancellationToken = default)
        => Task.FromResult(MountResult.Failed("Network shares aren't supported on this platform."));

    public Task UnmountAsync(string mountPoint, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}