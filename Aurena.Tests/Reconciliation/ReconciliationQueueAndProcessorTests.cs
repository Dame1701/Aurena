// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Reconciliation;
using Aurena.Infrastructure.Data;
using Aurena.Infrastructure.Data.Reconciliation;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Aurena.Tests.Reconciliation;

public sealed class ReconciliationQueueAndProcessorTests : IDisposable
{
    private const string Kind = "TestKind";

    private readonly SqliteConnection _connection;
    private readonly CapturingLogger<ReconciliationProcessor> _log = new();
    private readonly ServiceProvider _provider;

    public ReconciliationQueueAndProcessorTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();

        var services = new ServiceCollection();
        services.AddDbContext<AurenaContext>(o => o.UseSqlite(_connection));
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<AurenaContext>().Database.EnsureCreated();
    }

    private IServiceScopeFactory ScopeFactory => _provider.GetRequiredService<IServiceScopeFactory>();

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    private ReconciliationQueue NewQueue()
        => new(ScopeFactory);

    private ReconciliationProcessor NewProcessor(params IReconciliationHandler[] handlers)
    {
        // Re-register the context plus the handlers so the processor resolves both from one provider.
        var services = new ServiceCollection();
        services.AddDbContext<AurenaContext>(o => o.UseSqlite(_connection));
        foreach (var handler in handlers)
        {
            services.AddSingleton(handler);
        }

        var provider = services.BuildServiceProvider();
        return new ReconciliationProcessor(provider.GetRequiredService<IServiceScopeFactory>(), _log);
    }

    private List<string> ParkedMessages()
    {
        return _log.Entries
            .Where(e => e is { Level: LogLevel.Error or LogLevel.Warning } && e.Message.Contains("parked"))
            .Select(e => e.Message)
            .ToList();
    }

    private async Task<int> PendingCountAsync()
    {
        await using var ctx = new AurenaContext(
            new DbContextOptionsBuilder<AurenaContext>().UseSqlite(_connection).Options);
        return await ctx.PendingReconciliations.CountAsync();
    }

    [Fact]
    public async Task Enqueue_persists_a_pending_entry()
    {
        await NewQueue().EnqueueAsync(Kind, "target-1", "boom");

        Assert.Equal(1, await PendingCountAsync());
    }

    [Fact]
    public async Task Enqueue_is_idempotent_on_kind_and_target()
    {
        var queue = NewQueue();
        await queue.EnqueueAsync(Kind, "target-1");
        await queue.EnqueueAsync(Kind, "target-1", "second failure");

        Assert.Equal(1, await PendingCountAsync());
    }

    [Fact]
    public async Task Drain_runs_the_handler_and_removes_the_entry_on_success()
    {
        await NewQueue().EnqueueAsync(Kind, "target-1");
        var handler = TestData.RecordingHandler();

        await NewProcessor(handler).DrainAsync();

        await handler.Received(1).ReconcileAsync("target-1", Arg.Any<CancellationToken>());
        Assert.Equal(0, await PendingCountAsync());
    }

    [Fact]
    public async Task Drain_keeps_the_entry_and_records_the_error_on_failure()
    {
        await NewQueue().EnqueueAsync(Kind, "target-1");

        await NewProcessor(TestData.ThrowingHandler()).DrainAsync();

        await using var ctx = new AurenaContext(
            new DbContextOptionsBuilder<AurenaContext>().UseSqlite(_connection).Options);
        var entry = await ctx.PendingReconciliations.SingleAsync();
        Assert.Equal(1, entry.Attempts);
        Assert.NotNull(entry.LastError);
    }

    [Fact]
    public async Task Drain_parks_an_entry_after_the_attempt_cap()
    {
        await NewQueue().EnqueueAsync(Kind, "target-1");
        var processor = NewProcessor(TestData.ThrowingHandler());

        // Five attempts reach the cap; a sixth drain must not retry it again.
        for (var i = 0; i < 6; i++)
        {
            await processor.DrainAsync();
        }

        await using var ctx = new AurenaContext(
            new DbContextOptionsBuilder<AurenaContext>().UseSqlite(_connection).Options);
        var entry = await ctx.PendingReconciliations.SingleAsync();
        Assert.Equal(5, entry.Attempts); // capped, not 6
    }

    [Fact]
    public async Task Drain_logs_an_error_naming_the_entry_when_it_parks_at_the_cap()
    {
        await NewQueue().EnqueueAsync(Kind, "target-1");
        var processor = NewProcessor(TestData.ThrowingHandler());

        // Five failures reach the cap; the fifth is the one that parks it.
        for (var i = 0; i < 5; i++)
        {
            await processor.DrainAsync();
        }

        // Exactly one parked Error (the transition), naming the target — not one per failed attempt.
        var parked = _log.Entries
            .Where(e => e.Level == LogLevel.Error && e.Message.Contains("parked"))
            .ToList();
        var message = Assert.Single(parked).Message;
        Assert.Contains("target-1", message);
    }

    [Fact]
    public async Task ParkedSummary_warns_with_a_per_kind_count_when_entries_are_parked()
    {
        await NewQueue().EnqueueAsync(Kind, "target-1");
        var processor = NewProcessor(TestData.ThrowingHandler());
        for (var i = 0; i < 5; i++)
        {
            await processor.DrainAsync();
        }

        _log.Entries.Clear();
        await processor.LogParkedSummaryAsync();

        var summary = Assert.Single(ParkedMessages());
        Assert.Contains($"{Kind}=1", summary);
    }

    [Fact]
    public async Task ParkedSummary_is_silent_when_nothing_is_parked()
    {
        await NewQueue().EnqueueAsync(Kind, "target-1");

        await NewProcessor(TestData.RecordingHandler()).LogParkedSummaryAsync();

        Assert.Empty(ParkedMessages());
    }

    [Fact]
    public async Task Drain_leaves_an_entry_with_no_registered_handler_untouched()
    {
        await NewQueue().EnqueueAsync("UnknownKind", "target-1");

        await NewProcessor(TestData.RecordingHandler()).DrainAsync();

        Assert.Equal(1, await PendingCountAsync());
    }

    private static class TestData
    {
        // A handler for the test Kind that succeeds (records nothing of its own — assert via Received()).
        public static IReconciliationHandler RecordingHandler(string kind = Kind)
        {
            var handler = Substitute.For<IReconciliationHandler>();
            handler.Kind.Returns(kind);
            return handler;
        }

        // A handler for the test Kind whose ReconcileAsync always throws, to drive the retry/park path.
        public static IReconciliationHandler ThrowingHandler(string kind = Kind)
        {
            var handler = Substitute.For<IReconciliationHandler>();
            handler.Kind.Returns(kind);
            handler.ReconcileAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Throws(new InvalidOperationException("retry failed"));
            return handler;
        }
    }

    // Captures emitted log entries so a test can assert on level and rendered message.
    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable BeginScope<TState>(TState state) where TState : notnull
            => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel)
            => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add((logLevel, formatter(state, exception)));
        }

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();

            public void Dispose()
            {
            }
        }
    }
}