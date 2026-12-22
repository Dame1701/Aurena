// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Configuration;

namespace Aurena.Infrastructure.Data.Services;

/// <summary>
///     The <see cref="IFileRemover" /> seam: reads the live <see cref="DeletionSettings" /> singleton (kept
///     current by the host's DeletionSettingsCoordinator on the bus lane) and, per delete, either routes the
///     path to the OS trash via <see cref="ITrashService" /> or deletes it permanently — the historical
///     behaviour. Only reads the singleton, never mutates it.
/// </summary>
internal sealed class FileRemover(DeletionSettings settings, ITrashService trashService) : IFileRemover
{
    public async Task RemoveAsync(string path, CancellationToken cancellationToken = default)
    {
        var isDirectory = Directory.Exists(path);

        // Already gone — nothing to remove (mirrors the callers' existing existence checks / "no-op when absent").
        if (!isDirectory && !File.Exists(path))
        {
            return;
        }

        if (settings.MoveDeletedFilesToTrash)
        {
            await trashService.MoveToTrashAsync(path, cancellationToken);
            return;
        }

        // Preference off: the pre-existing permanent delete.
        if (isDirectory)
        {
            Directory.Delete(path, true);
        }
        else
        {
            File.Delete(path);
        }
    }
}