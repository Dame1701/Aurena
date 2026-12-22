// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;
using Aurena.Core.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aurena.Hosts.Backup;

// Creates automatic database snapshots on the user's chosen cadence and prunes old ones to the retention count.
// The "next due" moment is derived from the newest existing backup's age (BackupSettings has no last-run field),
// so the periodic check only bounds how promptly a due backup is noticed — a check that finds nothing due is a
// cheap no-op. Reads the live BackupSettings singleton, which BackupSettingsCoordinator keeps current on the bus
// lane; this service only reads it, so there is no shared-state race.
internal sealed class AutomaticBackupService(
    IDatabaseBackupService backups,
    BackupSettings settings,
    ILogger<AutomaticBackupService> logger) : BackgroundService
{
    // Let migrations and the rest of startup settle before the first check, so an initial backup never races the
    // schema-migration phase. Automatic backups are best-effort, so a modest delay costs nothing.
    private static readonly TimeSpan StartupDelay = TimeSpan.FromMinutes(1);

    // How often the due-date is re-evaluated. Well below any sane multi-day cadence, so a due backup is taken
    // within a few hours of falling due on a machine that stays running.
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(6);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(StartupDelay, stoppingToken);

            using var timer = new PeriodicTimer(CheckInterval);
            do
            {
                await RunIfDueAsync(stoppingToken);
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
    }

    private async Task RunIfDueAsync(CancellationToken cancellationToken)
    {
        if (!settings.AutomaticBackupsEnabled)
        {
            return;
        }

        var frequency = TimeSpan.FromDays(Math.Max(1, settings.FrequencyDays));
        var newest = backups.ListBackups().FirstOrDefault();
        if (newest is not null && DateTimeOffset.UtcNow - newest.CreatedUtc < frequency)
        {
            return;
        }

        try
        {
            await backups.CreateBackupAsync(cancellationToken);
            backups.PruneBackups(settings.RetentionCount);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Automatic database backup failed");
        }
    }
}