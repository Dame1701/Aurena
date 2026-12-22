// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace Kiosk.Plugin;

// Reboots / shuts down the host via logind (systemctl). On the Pi kiosk a polkit rule grants the
// kiosk user these actions without a password (deploy/pi5/aurena-power.rules).
internal sealed class SystemctlPowerService(ILogger<SystemctlPowerService> logger) : IPowerService
{
    public void Reboot()
    {
        Run("reboot");
    }

    public void Shutdown()
    {
        Run("poweroff");
    }

    private void Run(string verb)
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo("systemctl", verb)
            {
                UseShellExecute = false
            });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Power action 'systemctl {Verb}' failed", verb);
        }
    }
}