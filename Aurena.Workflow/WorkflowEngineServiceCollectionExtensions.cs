// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Infrastructure.Data;
using Aurena.Workflow.Abstractions;
using Aurena.Workflow.Execution;
using Aurena.Workflow.Persistence;
using Aurena.Workflow.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Aurena.Workflow;

/// <summary>
///     Registers the workflow engine: persistence, the scheduler/executor/recovery runtime, the node registry,
///     and the hosted service that boots it. Until the host calls this the engine does not exist at runtime —
///     the dark-build contract (§14). Node factories are contributed separately by each plugin via
///     <see cref="IWorkflowNodeRegistry" />.
/// </summary>
public static class WorkflowEngineServiceCollectionExtensions
{
    public static IServiceCollection AddWorkflowEngine(this IServiceCollection services)
    {
        // Persistence.
        services
            .AddDbContext<WorkflowEngineContext>()
            .AddUnitOfWork<WorkflowEngineContext>()
            .AddDatabaseMigrator<WorkflowEngineContext>();

        // Tuning + status sink. The bus-backed reporter publishes WorkflowStatusChangedEvent for the
        // Workflows tab (§12.5); the host always has the bus registered.
        services.TryAddSingleton(new WorkflowEngineOptions());
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IWorkflowStatusReporter, BusWorkflowStatusReporter>();

        // Runtime.
        services.TryAddSingleton<WorkflowNodeRegistry>();
        services.TryAddSingleton<IWorkflowNodeRegistry>(sp => sp.GetRequiredService<WorkflowNodeRegistry>());

        // Shared by both loudness nodes (submit-time groups and pool-scoped run-time groups); resolved into
        // each node's per-workflow scope by ActivatorUtilities, so it must be registered here.
        services.TryAddSingleton<LoudnessGroupMeasurer>();
        services.TryAddSingleton<WorkflowExecutor>();
        services.TryAddSingleton<WorkflowScheduler>();
        services.TryAddSingleton<WorkflowRecoveryService>();
        services.TryAddSingleton<IWorkflowEngine, WorkflowSubmissionService>();

        // Nodes reach the engine by reflection at boot (see WorkflowNodeDiscovery) — there is no per-node
        // registration to write. Scan the app's loaded assemblies; only those referencing the abstractions can
        // define a node, and the engine's own nodes (file-copy, verify-sources) are found the same way.
        services.TryAddSingleton(sp => new WorkflowNodeDiscovery(
            AppDomain.CurrentDomain.GetAssemblies,
            sp.GetRequiredService<ILogger<WorkflowNodeDiscovery>>()));

        // The degenerate descriptor — the payload carries the mappings. Domain descriptors come from plugins.
        services.AddSingleton<IFileCollectionDescriptorProvider, ExplicitFileMappingDescriptorProvider>();

        services.AddHostedService<WorkflowEngineHostedService>();

        return services;
    }
}