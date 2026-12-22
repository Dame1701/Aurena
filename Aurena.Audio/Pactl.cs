// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;

namespace Aurena.Audio;

// Running `pactl` and handing back what it printed. Shared because two things need to ask the sound server
// questions — what rate the default sink runs at, and which card is behind it — and neither is worth its
// own copy of process plumbing.
//
// Every failure is null rather than an exception: no pactl on the box, no server running, no permission,
// or a server wedged long enough to hit the timeout are all ordinary states on a Linux desktop, and each
// caller already has an answer for "don't know".
[SupportedOSPlatform("linux")]
internal static class Pactl
{
    // A wedged sound server must not wedge the caller with it.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);

    internal static string? Run(ILogger logger, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "pactl",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo);
        if (process is null)
        {
            return null;
        }

        var output = process.StandardOutput.ReadToEnd();
        if (!process.WaitForExit((int)Patience.TotalMilliseconds))
        {
            process.Kill(true);
            logger.LogDebug("pactl: gave up waiting for `pactl {Arguments}`", string.Join(' ', arguments));
            return null;
        }

        return process.ExitCode == 0 ? output : null;
    }
}
