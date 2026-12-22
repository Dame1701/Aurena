// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.Events;
using Aurena.Core.TypedIds;
using Aurena.Hosts.Workflows;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Aurena.Tests.UI;

// Eviction deletes the overflowed workflow from the database on a fire-and-forget task (the trigger is a
// synchronous list mutation, so it can't be awaited). A fault from that delete must be logged rather than
// vanishing as an unobserved-task exception — otherwise a failing retention delete leaves rows behind
// silently, the exact "invisible pile" the history feature exists to prevent.
public sealed class WorkflowsHubFaultObservationTests
{
    private readonly SyncBus _bus = new();
    private readonly IWorkflowEngine _engine = Substitute.For<IWorkflowEngine>();
    private readonly RecordingLogger<WorkflowsHubViewModel> _logger = new();

    public WorkflowsHubFaultObservationTests()
    {
        _engine.GetFinishedAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(ImmutableArray<FinishedWorkflow>.Empty);
        _engine.GetActiveAsync(Arg.Any<CancellationToken>())
            .Returns(ImmutableArray<WorkflowStatusSnapshot>.Empty);
    }

    [Fact]
    public async Task WhenEvictingTheOverflowedWorkflowFails_TheFaultIsLogged()
    {
        _engine.DeleteAsync(Arg.Any<WorkflowId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<bool>(new InvalidOperationException("delete blew up")));
        var limit = WorkflowsSettings.MinimumRecent;
        var hub = CreateHub(limit);
        await ActivateAsync(hub);

        // One more than the limit, so the oldest overflows and is evicted (and deleted).
        Publish(WorkflowId.Generate(), WorkflowStatus.Completed);
        for (var i = 0; i < limit; i++)
        {
            Publish(WorkflowId.Generate(), WorkflowStatus.Completed);
        }

        var entry = await WaitForErrorAsync();
        Assert.NotNull(entry.Exception);
        Assert.IsType<InvalidOperationException>(entry.Exception);
    }

    private async Task<(LogLevel Level, Exception? Exception)> WaitForErrorAsync()
    {
        // Fire-and-forget: give the wrapped continuation a moment to observe and record the fault.
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(2);
        while (DateTime.UtcNow < deadline)
        {
            if (_logger.Entries.FirstOrDefault(e => e.Level == LogLevel.Error) is { Exception: not null } hit)
            {
                return hit;
            }

            await Task.Delay(10);
        }

        return Assert.Single(_logger.Entries, e => e.Level == LogLevel.Error);
    }

    private WorkflowsHubViewModel CreateHub(int maxRecent)
    {
        var registry = Substitute.For<IWorkflowNodeRegistry>();
        registry.TryGetDisplay(Arg.Any<string>(), out Arg.Any<WorkflowNodeDisplay>())
            .Returns(call =>
            {
                call[1] = new WorkflowNodeDisplay("Step", "A step", "Circle");
                return true;
            });

        return new WorkflowsHubViewModel(
            _bus, _engine, registry, new WorkflowsSettings
            {
                MaxRecent = maxRecent
            },
            new ImmediateDispatcher(), _logger);
    }

    private static async Task ActivateAsync(WorkflowsHubViewModel hub)
    {
        hub.Activator.Activate();
        await Task.Yield();
    }

    private void Publish(WorkflowId id, WorkflowStatus status) =>
        _bus.Publish(new WorkflowStatusChangedEvent(new WorkflowStatusSnapshot(
            id, "Demo", null, ImmutableArray.Create("write-tags", "file-copy"), 0, 0, 0, 0, null, status)));

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, Exception? Exception)> Entries { get; } = [];

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, exception));

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();

            public void Dispose()
            {
            }
        }
    }
}