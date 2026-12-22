// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Workflow.Execution;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aurena.Workflow.Scheduling;

/// <summary>
///     Boots the engine: discovers every node by reflection into the registry, runs launch recovery once, then
///     hands control to the scheduler loop for the app's lifetime (§11 step 4 — a single kick, then
///     node-completion events self-sustain the cascade). Registered after the schema-migration phase so the
///     tables exist before recovery reads them; discovery runs before recovery so a recovered workflow's node
///     resolves.
/// </summary>
internal sealed class WorkflowEngineHostedService(
    WorkflowRecoveryService recovery,
    WorkflowScheduler scheduler,
    WorkflowNodeRegistry registry,
    WorkflowNodeDiscovery discovery,
    ILogger<WorkflowEngineHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Workflow engine starting");
        discovery.PopulateInto(registry);

        await recovery.RecoverAsync(stoppingToken);
        await scheduler.RunAsync(stoppingToken);
    }
}