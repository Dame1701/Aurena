// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using Aurena.Core.Services;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;

namespace Aurena;

// Relaunches Aurena, then shuts the current instance down. Used after a restore is staged so the swap-on-launch
// path (DatabaseRestore) runs in a clean process. The new instance carries the same launch args plus --restarted,
// which tells the single-instance guard in AurenaHost to wait for this instance to exit before taking over (the
// handoff), so the relaunch is never rejected as a duplicate. Kiosk/test flags are preserved so an appliance
// restarts into the same mode.
internal sealed class AppRestartService(ILogger<AppRestartService> logger) : IAppRestartService
{
    public void Restart()
    {
        var exe = Environment.ProcessPath;
        if (exe is null)
        {
            logger.LogError("Cannot restart: the process path is unavailable");
            return;
        }

        try
        {
            var startInfo = new ProcessStartInfo(exe)
            {
                UseShellExecute = false
            };
            foreach (var arg in Environment.GetCommandLineArgs().Skip(1))
            {
                startInfo.ArgumentList.Add(arg);
            }

            if (!startInfo.ArgumentList.Contains("--restarted"))
            {
                startInfo.ArgumentList.Add("--restarted");
            }

            Process.Start(startInfo);
            logger.LogInformation("Relaunching Aurena to complete the restore");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to relaunch Aurena");
            return;
        }

        // Shut the current instance down on the UI thread. The new process waits on the single-instance mutex
        // until this one exits and the OS releases it.
        Dispatcher.UIThread.Post(() =>
            (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown());
    }
}