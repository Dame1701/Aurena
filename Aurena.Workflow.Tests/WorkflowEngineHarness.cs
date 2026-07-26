// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Aurena.Workflow.Execution;
using Aurena.Workflow.Persistence;
using Aurena.Workflow.Scheduling;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Workflow.Tests;

/// <summary>
///     Drives the whole engine against an isolated in-memory SQLite database and a single configurable fake
///     node — the Phase-1 test harness (§14). The scheduler loop runs; tests submit workflows and wait on the
///     persisted terminal state.
/// </summary>
internal sealed class WorkflowEngineHarness : IAsyncDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _loop;

    public WorkflowEngineHarness(
        FakeNodeMonitor monitor,
        WorkflowEngineOptions? options = null,
        IWorkflowStatusReporter? statusReporter = null)
    {
        Monitor = monitor;

        // A uniquely-named shared-cache in-memory database, not a bare ":memory:" connection. The engine runs
        // several DbContexts concurrently (the executor plus the harness's polling reads), and a single shared
        // connection has them race to register SQLite's custom functions on it ("database is locked"). With a
        // named shared-cache DB each context opens its own connection, so write contention waits on the busy
        // timeout instead of throwing. This keep-alive connection holds the in-memory DB alive for the harness.
        var connectionString = $"DataSource=file:wf-{Guid.NewGuid():N}?mode=memory&cache=shared";
        _connection = new SqliteConnection(connectionString);
        _connection.Open();

        var services = new ServiceCollection();
        services.AddSingleton(options ?? new WorkflowEngineOptions
        {
            SlotCount = 3,
            RetryCeiling = 3,
            RetryBackoff = _ => TimeSpan.Zero,
        });
        services.AddSingleton(monitor);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddDbContext<WorkflowEngineContext>(o => o.UseSqlite(connectionString));
        services.AddSingleton<WorkflowNodeRegistry>();
        services.AddSingleton<IWorkflowNodeRegistry>(sp => sp.GetRequiredService<WorkflowNodeRegistry>());
        services.AddSingleton<IWorkflowStatusReporter>(statusReporter ?? new NullWorkflowStatusReporter());
        services.AddSingleton<WorkflowExecutor>();
        services.AddSingleton<WorkflowScheduler>();
        services.AddSingleton<WorkflowRecoveryService>();
        services.AddSingleton<IWorkflowEngine, WorkflowSubmissionService>();

        _provider = services.BuildServiceProvider();

        using (var scope = _provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<WorkflowEngineContext>().Database.EnsureCreated();
        }

        _provider.GetRequiredService<WorkflowNodeRegistry>()
            .Register(
                "fake",
                new WorkflowNodeDisplay("Fake", "A test double node", "Circle"),
                sp => new FakeNode(sp.GetRequiredService<FakeNodeMonitor>()));

        _loop = Task.Run(() => _provider.GetRequiredService<WorkflowScheduler>().RunAsync(_cts.Token));
    }

    public FakeNodeMonitor Monitor { get; }

    public IWorkflowEngine Engine => _provider.GetRequiredService<IWorkflowEngine>();

    public Task<WorkflowId> SubmitAsync(string kind, WorkflowResourceKey? exclusiveKey, params string[] markers)
        => Engine.SubmitAsync(new WorkflowDefinition(
            kind,
            [.. markers.Select(m => new WorkflowNodeDefinition("fake", new FakeParameters(m)))],
            exclusiveKey));

    /// <summary>Insert a workflow already mid-flight (State=Running), as a crash would have left it.</summary>
    public async Task<WorkflowId> SeedRunningWorkflowAsync(int currentNodeIndex, params string[] markers)
    {
        var id = WorkflowId.Generate();
        await using var scope = _provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkflowEngineContext>();
        context.Workflows.Add(new WorkflowRecord
        {
            Id = id,
            Kind = "seeded",
            State = WorkflowRunState.Running,
            CurrentNodeIndex = currentNodeIndex,
            CreatedAtUtc = DateTime.UtcNow,
            Nodes = [.. markers.Select((m, i) => new WorkflowNodeRecord
            {
                WorkflowId = id,
                NodeIndex = i,
                LogicalName = "fake",
                ParametersJson = $"{{\"Marker\":\"{m}\"}}",
                State = i < currentNodeIndex ? WorkflowNodeState.Succeeded : WorkflowNodeState.Pending,
            })],
        });
        await context.SaveChangesAsync();
        return id;
    }

    public Task RecoverAsync()
        => _provider.GetRequiredService<WorkflowRecoveryService>().RecoverAsync(CancellationToken.None);

    /// <summary>Whether the workflow's record is still persisted at all — what delete is judged on.</summary>
    public async Task<bool> ExistsAsync(WorkflowId id)
    {
        await using var scope = _provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkflowEngineContext>();
        return await context.Workflows.AnyAsync(w => w.Id == id);
    }

    public async Task<WorkflowRunState> GetStateAsync(WorkflowId id)
    {
        await using var scope = _provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkflowEngineContext>();
        var record = await context.Workflows.SingleAsync(w => w.Id == id);
        return record.State;
    }

    public async Task<WorkflowRunState> WaitForTerminalAsync(WorkflowId id, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(5));
        while (DateTime.UtcNow < deadline)
        {
            var state = await GetStateAsync(id);
            if (state is WorkflowRunState.Completed or WorkflowRunState.Faulted or WorkflowRunState.Cancelled)
            {
                return state;
            }

            await Task.Delay(15);
        }

        return await GetStateAsync(id);
    }

    /// <summary>Wait until at least <paramref name="count" /> node bodies have begun.</summary>
    public async Task WaitForStartsAsync(int count, TimeSpan? timeout = null)
    {
        using var timeoutCts = new CancellationTokenSource(timeout ?? TimeSpan.FromSeconds(5));
        for (var i = 0; i < count; i++)
        {
            await Monitor.StartedSignal.WaitAsync(timeoutCts.Token);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync();
        Monitor.ReleaseGate();
        try
        {
            await _loop;
        }
        catch (OperationCanceledException)
        {
        }

        await _provider.DisposeAsync();
        _connection.Dispose();
    }
}
