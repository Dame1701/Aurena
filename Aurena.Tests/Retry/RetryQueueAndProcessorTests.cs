using Aurena.Core.Retry;
using Aurena.Infrastructure;
using Aurena.Infrastructure.Retry;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.Retry;

public sealed class RetryQueueAndProcessorTests : IDisposable
{
    private const string Kind = "TestKind";

    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;

    public RetryQueueAndProcessorTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();

        var services = new ServiceCollection();
        services.AddDbContext<AurenaContext>(o => o.UseSqlite(_connection));
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<AurenaContext>().Database.EnsureCreated();
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    private IServiceScopeFactory ScopeFactory => _provider.GetRequiredService<IServiceScopeFactory>();

    private RetryQueue NewQueue() => new(ScopeFactory);

    private RetryProcessor NewProcessor(params IRetryHandler[] handlers)
    {
        // Re-register the context plus the handlers so the processor resolves both from one provider.
        var services = new ServiceCollection();
        services.AddDbContext<AurenaContext>(o => o.UseSqlite(_connection));
        foreach (var handler in handlers)
        {
            services.AddSingleton(handler);
        }

        var provider = services.BuildServiceProvider();
        return new RetryProcessor(
            provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<RetryProcessor>.Instance);
    }

    private async Task<int> PendingCountAsync()
    {
        await using var ctx = new AurenaContext(
            new DbContextOptionsBuilder<AurenaContext>().UseSqlite(_connection).Options);
        return await ctx.PendingRetries.CountAsync();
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
        var handler = new RecordingHandler(Kind);

        await NewProcessor(handler).DrainAsync();

        Assert.Equal(["target-1"], handler.Handled);
        Assert.Equal(0, await PendingCountAsync());
    }

    [Fact]
    public async Task Drain_keeps_the_entry_and_records_the_error_on_failure()
    {
        await NewQueue().EnqueueAsync(Kind, "target-1");

        await NewProcessor(new ThrowingHandler(Kind)).DrainAsync();

        await using var ctx = new AurenaContext(
            new DbContextOptionsBuilder<AurenaContext>().UseSqlite(_connection).Options);
        var entry = await ctx.PendingRetries.SingleAsync();
        Assert.Equal(1, entry.Attempts);
        Assert.NotNull(entry.LastError);
    }

    [Fact]
    public async Task Drain_parks_an_entry_after_the_attempt_cap()
    {
        await NewQueue().EnqueueAsync(Kind, "target-1");
        var processor = NewProcessor(new ThrowingHandler(Kind));

        // Five attempts reach the cap; a sixth drain must not retry it again.
        for (var i = 0; i < 6; i++)
        {
            await processor.DrainAsync();
        }

        await using var ctx = new AurenaContext(
            new DbContextOptionsBuilder<AurenaContext>().UseSqlite(_connection).Options);
        var entry = await ctx.PendingRetries.SingleAsync();
        Assert.Equal(5, entry.Attempts); // capped, not 6
    }

    [Fact]
    public async Task Drain_leaves_an_entry_with_no_registered_handler_untouched()
    {
        await NewQueue().EnqueueAsync("UnknownKind", "target-1");

        await NewProcessor(new RecordingHandler(Kind)).DrainAsync();

        Assert.Equal(1, await PendingCountAsync());
    }

    private sealed class RecordingHandler(string kind) : IRetryHandler
    {
        public List<string> Handled { get; } = [];
        public string Kind { get; } = kind;

        public Task RetryAsync(string targetId, CancellationToken cancellationToken = default)
        {
            Handled.Add(targetId);
            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingHandler(string kind) : IRetryHandler
    {
        public string Kind { get; } = kind;

        public Task RetryAsync(string targetId, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("retry failed");
    }
}
