// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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
    private readonly object _lock = new();
    private readonly ConcurrentDictionary<string, int> _attempts = new(StringComparer.Ordinal);
    private TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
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

    public void ReleaseGate() => _gate.TrySetResult();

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

/// <summary>The one node kind the harness registers (logical name "fake"); its behaviour comes from the monitor.</summary>
internal sealed class FakeNode(FakeNodeMonitor monitor) : WorkflowNode<FakeParameters>
{
    public override Task<WorkflowOutcome> StartAsync(IWorkflowNodeContext context, CancellationToken cancellationToken)
        => monitor.RunAsync(Parameters.Marker, cancellationToken);
}
