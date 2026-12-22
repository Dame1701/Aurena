// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;

namespace Aurena.Infrastructure.Data.Services;

// Runs an external process and captures its result. Shared by the per-OS share mounters, whose real work is a
// single command invocation. Reads both output streams concurrently, then waits — so a process that fills one
// pipe while we block on the other can't deadlock.
internal static class ProcessExecution
{
    public static async Task<ProcessResult> RunAsync(
        string file, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = file,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)
                            ?? throw new InvalidOperationException($"Couldn't start {file}.");

        var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        return new ProcessResult(process.ExitCode, await stdoutTask, await stderrTask);
    }
}

internal readonly record struct ProcessResult(int ExitCode, string Stdout, string Stderr);