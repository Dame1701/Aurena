// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure.Data.Services;

/// <summary>
///     The Linux <see cref="ITrashService" />: <c>gio trash</c>, the freedesktop.org trash mechanism the desktop
///     file managers use, so a deleted path lands in the same Trash the user empties from their file manager
///     (with the restore metadata gio writes). Handles both files and folders.
/// </summary>
/// <remarks>
///     Argument building is a pure static method so it is unit-tested without a desktop; the process execution
///     needs a real session (and gio present), exercised opt-in.
/// </remarks>
internal sealed class LinuxTrashService(ILogger<LinuxTrashService> logger) : ITrashService
{
    public async Task MoveToTrashAsync(string path, CancellationToken cancellationToken = default)
    {
        var (file, arguments) = BuildGioTrash(path);
        var (exitCode, _, stderr) = await ProcessExecution.RunAsync(file, arguments, cancellationToken);
        if (exitCode != 0)
        {
            var message = string.IsNullOrWhiteSpace(stderr) ? $"gio trash exited {exitCode}" : stderr.Trim();
            logger.LogWarning("Moving '{Path}' to the Trash failed: {Error}", path, message);
            throw new IOException($"Couldn't move '{path}' to the Trash: {message}");
        }
    }

    // gio trash -- <path>. The '--' ends option parsing so a path starting with '-' is still treated as a file.
    internal static (string File, IReadOnlyList<string> Arguments) BuildGioTrash(string path)
        => ("gio", ["trash", "--", path]);
}