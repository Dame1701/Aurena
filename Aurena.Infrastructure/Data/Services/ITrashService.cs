// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Infrastructure.Data.Services;

/// <summary>
///     Moves a file or directory to the OS trash / recycle bin. Platform-selected like <c>IShareMounter</c>: a
///     per-OS implementation where one exists, a null implementation elsewhere. Internal to Infrastructure — the
///     only consumer is <see cref="FileRemover" />, which layers the user's "move to Trash" preference on top;
///     callers depend on the Core <c>IFileRemover</c> seam, never this.
/// </summary>
/// <remarks>
///     Throws on failure, matching the <c>Directory.Delete</c> contract, so a trash that could not be performed
///     is never silently downgraded to a permanent delete (which would defeat the whole point of the setting).
/// </remarks>
internal interface ITrashService
{
    Task MoveToTrashAsync(string path, CancellationToken cancellationToken = default);
}