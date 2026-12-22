// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Concurrent;
using Aurena.Workflow.Abstractions;

namespace Aurena.Workflow.Tests;

/// <summary>The typed template for the harness's single configurable node.</summary>
public sealed record FakeParameters(string Marker) : IWorkflowNodeParameters;

/// <summary>
///     Shared control/observation surface for the fake node, injected into every node instance. Lets a test
///     script behaviour (fail N times, gate execution) and observe it (start count, peak concurrency) without
///     the node carrying any state itself.
/// </summary>
public sealed class FakeNodeMonitor
{
    private readonly ConcurrentDictionary<string, int> _attempts = new(StringComparer.Ordinal);
    private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object _lock = new();
    private readonly ConcurrentBag<string> _rolledBack = [];
    private int _concurrent;

    /// <summary>Released once each time a node body begins (across retries) — a test awaits it to sync.</summary>
    public SemaphoreSlim StartedSignal { get; } = new(0);

    public int TotalStarts { get; private set; }

    public int MaxConcurrency { get; private set; }

    /// <summary>When true, node bodies block on the gate until <see cref="ReleaseGate" />.</summary>
    public bool Gated { get; init; }

    /// <summary>How many attempts fail before a node succeeds (0 = succeed first time; large = never succeed).</summary>
    public int FailuresBeforeSuccess { get; init; }

    /// <summary>
    ///     Makes the body do work it cannot interrupt for this long, then succeed — a node that does not honour
    ///     its cancellation token. Real nodes look like this whenever they are mid-way through file I/O that has
    ///     no token to give (writing sidecars, say), so a cancel arriving here is answered with
    ///     <see cref="WorkflowOutcome.Succeeded" /> rather than <see cref="WorkflowOutcome.Cancelled" />.
    /// </summary>
    public TimeSpan UninterruptibleWork { get; init; }

    /// <summary>The markers of the nodes whose rollback ran, so a test can assert what was unwound.</summary>
    public IReadOnlyCollection<string> RolledBack => _rolledBack;

    public void ReleaseGate() => _gate.TrySetResult();

    public void RecordRollback(string marker) => _rolledBack.Add(marker);

    public async Task<WorkflowOutcome> RunAsync(string marker, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            _concurrent++;
            TotalStarts++;
            MaxConcurrency = Math.Max(MaxConcurrency, _concurrent);
        }

        StartedSignal.Release();

        try
        {
            if (UninterruptibleWork > TimeSpan.Zero)
            {
                // Deliberately NOT passed the token — that is the whole point of this switch.
                await Task.Delay(UninterruptibleWork);
            }

            if (Gated)
            {
                await _gate.Task.WaitAsync(cancellationToken);
            }

            var attempt = _attempts.AddOrUpdate(marker, 1, (_, n) => n + 1);
            return attempt <= FailuresBeforeSuccess ? WorkflowOutcome.Failed : WorkflowOutcome.Succeeded;
        }
        finally
        {
            lock (_lock)
            {
                _concurrent--;
            }
        }
    }
}

/// <summary>Identity for the harness's fake node.</summary>
internal sealed class FakeNodeIdentity() : NodeIdentity("fake", new WorkflowNodeDisplay("Fake", "A fake node", "Circle"));

/// <summary>The default node kind the harness registers (logical name "fake"); its behaviour comes from the monitor.</summary>
internal sealed class FakeNode(FakeNodeMonitor monitor) : WorkflowNode<FakeNodeIdentity, FakeParameters>
{
    public override Task<WorkflowOutcome> StartAsync(IWorkflowNodeContext context, CancellationToken cancellationToken)
        => monitor.RunAsync(Parameters.Marker, cancellationToken);
}

/// <summary>Identity for the harness's node that cannot survive a restart.</summary>
internal sealed class VolatileFakeNodeIdentity() : NodeIdentity(
    "fake-volatile", new WorkflowNodeDisplay("Fake volatile", "A node that cannot resume after a restart", "Circle"));

/// <summary>
///     A node in the <c>cd-rip</c> shape: it runs like any other, but an interrupted run of it must never be
///     picked up again at launch (§19). Its rollback reports itself to the monitor, which is how a test sees
///     that recovery unwound exactly the in-flight node and nothing else.
/// </summary>
internal sealed class VolatileFakeNode(FakeNodeMonitor monitor)
    : WorkflowNode<VolatileFakeNodeIdentity, FakeParameters>, INonResumableAfterRestart
{
    public override Task<WorkflowOutcome> StartAsync(IWorkflowNodeContext context, CancellationToken cancellationToken)
        => monitor.RunAsync(Parameters.Marker, cancellationToken);

    public override ValueTask RollbackAsync(IWorkflowNodeContext context, CancellationToken cancellationToken)
    {
        monitor.RecordRollback(Parameters.Marker);
        return default;
    }
}