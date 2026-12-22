// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _loop;
    private readonly ServiceProvider _provider;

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
            RetryBackoff = _ => TimeSpan.Zero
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

        var registry = _provider.GetRequiredService<WorkflowNodeRegistry>();
        registry.Register(
            FakeNode.LogicalName,
            new WorkflowNodeDisplay("Fake", "A test double node", "Circle"),
            true,
            sp => new FakeNode(sp.GetRequiredService<FakeNodeMonitor>()));
        registry.Register(
            VolatileFakeNode.LogicalName,
            new WorkflowNodeDisplay("Fake volatile", "A test double node that cannot resume", "Circle"),
            false,
            sp => new VolatileFakeNode(sp.GetRequiredService<FakeNodeMonitor>()));

        _loop = Task.Run(() => _provider.GetRequiredService<WorkflowScheduler>().RunAsync(_cts.Token));
    }

    public FakeNodeMonitor Monitor { get; }

    public IWorkflowEngine Engine => _provider.GetRequiredService<IWorkflowEngine>();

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

    public Task<WorkflowId> SubmitAsync(string kind, WorkflowResourceKey? exclusiveKey, params string[] markers)
        => SubmitAsync(kind, exclusiveKey, null, markers);

    /// <summary>
    ///     Submit attributed to a submitter (§18). Deliberately <b>not</b> an overload of
    ///     <see cref="SubmitAsync(string, WorkflowResourceKey?, string[])" />: with a trailing
    ///     <c>params string[]</c>, an extra leading string is indistinguishable from the first marker, and
    ///     overload resolution silently swallows one into <c>origin</c>.
    /// </summary>
    public Task<WorkflowId> SubmitWithOriginAsync(
        string origin, string kind, WorkflowResourceKey? exclusiveKey, params string[] markers)
        => SubmitAsync(kind, exclusiveKey, origin, markers);

    private Task<WorkflowId> SubmitAsync(
        string kind, WorkflowResourceKey? exclusiveKey, string? origin, string[] markers)
        => Engine.SubmitAsync(new WorkflowDefinition(
            kind,
            [.. markers.Select(m => new WorkflowNodeDefinition(FakeNode.LogicalName, new FakeParameters(m)))],
            exclusiveKey,
            origin));

    /// <summary>
    ///     Insert a workflow already mid-flight (State=Running), as a crash would have left it. Each node is
    ///     given as its logical name plus the marker its behaviour is scripted by, so a chain can mix node kinds.
    /// </summary>
    public Task<WorkflowId> SeedRunningWorkflowAsync(
        int currentNodeIndex, params (string LogicalName, string Marker)[] nodes)
        => SeedRunningWorkflowAsync(null, currentNodeIndex, nodes);

    /// <summary>As above, but attributed to a submitter — what §18's re-attachment is matched on.</summary>
    public async Task<WorkflowId> SeedRunningWorkflowAsync(
        string? origin, int currentNodeIndex, params (string LogicalName, string Marker)[] nodes)
    {
        var id = WorkflowId.Generate();
        await using var scope = _provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkflowEngineContext>();
        context.Workflows.Add(new WorkflowRecord
        {
            Id = id,
            Kind = "seeded",
            Origin = origin,
            State = WorkflowRunState.Running,
            CurrentNodeIndex = currentNodeIndex,
            CreatedAtUtc = DateTime.UtcNow,
            Nodes =
            [
                .. nodes.Select((n, i) => new WorkflowNodeRecord
                {
                    WorkflowId = id,
                    NodeIndex = i,
                    LogicalName = n.LogicalName,
                    ParametersJson = $"{{\"Marker\":\"{n.Marker}\"}}",
                    State = i < currentNodeIndex ? WorkflowNodeState.Succeeded : WorkflowNodeState.Pending
                })
            ]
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

    /// <summary>The per-node states in node order — what a rollback/fault is judged to have touched.</summary>
    public async Task<IReadOnlyList<WorkflowNodeState>> GetNodeStatesAsync(WorkflowId id)
    {
        await using var scope = _provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkflowEngineContext>();
        return await context.Nodes
            .Where(n => n.WorkflowId == id)
            .OrderBy(n => n.NodeIndex)
            .Select(n => n.State)
            .ToListAsync();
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
}