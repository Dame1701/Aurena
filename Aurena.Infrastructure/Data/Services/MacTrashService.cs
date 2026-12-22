// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure.Data.Services;

/// <summary>
///     The macOS <see cref="ITrashService" />: asks Finder to delete the path via <c>osascript</c>, which moves
///     it to the user's Trash with a working "Put Back" (a manual move to <c>~/.Trash</c> would not record the
///     original location). Handles both files and folders.
/// </summary>
/// <remarks>
///     The AppleScript building — the fiddly part (escaping a path that may contain quotes or backslashes) — is a
///     pure static method so it is unit-tested without touching Finder; only the process execution needs a real
///     desktop session, exercised opt-in.
/// </remarks>
internal sealed class MacTrashService(ILogger<MacTrashService> logger) : ITrashService
{
    public async Task MoveToTrashAsync(string path, CancellationToken cancellationToken = default)
    {
        var (file, arguments) = BuildOsascript(path);
        var (exitCode, _, stderr) = await ProcessExecution.RunAsync(file, arguments, cancellationToken);
        if (exitCode != 0)
        {
            var message = string.IsNullOrWhiteSpace(stderr) ? $"osascript exited {exitCode}" : stderr.Trim();
            logger.LogWarning("Moving '{Path}' to the Trash failed: {Error}", path, message);
            throw new IOException($"Couldn't move '{path}' to the Trash: {message}");
        }
    }

    // osascript -e 'tell application "Finder" to delete POSIX file "<path>"'. Finder's delete is a move-to-Trash.
    internal static (string File, IReadOnlyList<string> Arguments) BuildOsascript(string path)
        => ("/usr/bin/osascript", ["-e", $"tell application \"Finder\" to delete POSIX file \"{EscapeForAppleScript(path)}\""]);

    // Escape the two characters that are special inside an AppleScript double-quoted string literal, so a path
    // containing a quote or a backslash can't break out of the string.
    internal static string EscapeForAppleScript(string path)
        => path.Replace("\\", "\\\\").Replace("\"", "\\\"");
}