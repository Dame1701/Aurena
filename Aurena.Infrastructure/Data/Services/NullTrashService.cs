// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Infrastructure.Data.Services;

/// <summary>
///     The <see cref="ITrashService" /> for platforms without a trash implementation. It throws rather than
///     silently deleting permanently: when the user has asked for the safety of the Trash, a delete that cannot
///     honour that must fail loudly (the caller reports it and leaves the files in place) rather than quietly
///     erase them. The three desktop OSs all have a real implementation, so this only ever binds on exotic hosts.
/// </summary>
internal sealed class NullTrashService : ITrashService
{
    public Task MoveToTrashAsync(string path, CancellationToken cancellationToken = default)
        => throw new PlatformNotSupportedException("Moving files to the Trash isn't supported on this platform.");
}