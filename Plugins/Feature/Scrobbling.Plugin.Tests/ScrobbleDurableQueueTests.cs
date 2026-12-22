// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Scrobbling.Plugin.Data;
using Scrobbling.Plugin.Data.Models;
using Scrobbling.Plugin.Data.Repository;
using Scrobbling.Plugin.Events;
using Scrobbling.Plugin.Scrobbling;

namespace Scrobbling.Plugin.Tests;

// Exercises the durable outbox and the flush loop against a real (in-memory) SQLite context — the "does it
// survive a restart / an outage" behaviour that only a real store proves.
public sealed class ScrobbleDurableQueueTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 8, 13, 12, 0, 0, DateTimeKind.Utc);
    private readonly FixedTimeProvider _clock = new(Now);

    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;

    public ScrobbleDurableQueueTests()
    {
        // A shared open :memory: connection keeps one database alive across contexts, so a second context
        // stands in for "the app restarted and reopened the same file".
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var services = new ServiceCollection();
        services.AddDbContext<ScrobbleContext>(o => o.UseSqlite(_connection));
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ScrobbleContext>().Database.EnsureCreated();
    }

    private IServiceScopeFactory ScopeFactory => _provider.GetRequiredService<IServiceScopeFactory>();

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    private static Listen Listen(string track = "Track", DateTime? at = null)
        => new(track, "Artist", "Album", TimeSpan.FromMinutes(5), at ?? Now);

    private ScrobbleContext NewContext() => new(
        new DbContextOptionsBuilder<ScrobbleContext>().UseSqlite(_connection).Options);

    // A queue fanning out to a single active ListenBrainz destination — the default for these tests.
    private DurableScrobbleQueue Queue()
        => new(ScopeFactory, [new FakeScrobbler()]);

    private ScrobbleFlushService CreateFlush(FakeScrobbler scrobbler, SyncBus bus, bool active = true)
    {
        scrobbler.IsActive = active;
        return new ScrobbleFlushService(ScopeFactory, [scrobbler], bus, _clock,
            NullLogger<ScrobbleFlushService>.Instance);
    }

    [Fact]
    public async Task Enqueue_writes_one_row_per_active_destination()
    {
        var queue = new DurableScrobbleQueue(ScopeFactory,
            [new FakeScrobbler(), new FakeScrobbler(ScrobbleTargets.LastFm)]);

        await queue.EnqueueAsync(Listen("A"), CancellationToken.None);

        await using var reopened = NewContext();
        var targets = reopened.PendingListens.Select(p => p.Target).OrderBy(t => t).ToList();
        Assert.Equal([ScrobbleTargets.LastFm, ScrobbleTargets.ListenBrainz], targets);
    }

    [Fact]
    public async Task Enqueue_skips_an_inactive_destination()
    {
        var queue = new DurableScrobbleQueue(ScopeFactory,
        [
            new FakeScrobbler(), new FakeScrobbler(ScrobbleTargets.LastFm)
            {
                IsActive = false
            }
        ]);

        await queue.EnqueueAsync(Listen("A"), CancellationToken.None);

        await using var reopened = NewContext();
        var row = Assert.Single(reopened.PendingListens);
        Assert.Equal(ScrobbleTargets.ListenBrainz, row.Target);
    }

    [Fact]
    public async Task FlushDue_drains_each_destination_independently()
    {
        var queue = new DurableScrobbleQueue(ScopeFactory,
            [new FakeScrobbler(), new FakeScrobbler(ScrobbleTargets.LastFm)]);
        await queue.EnqueueAsync(Listen("A"), CancellationToken.None);

        // ListenBrainz accepts; Last.fm is unreachable this pass.
        var lb = new FakeScrobbler
        {
            SubmitResult = ScrobbleResult.Submitted
        };
        var lastFm = new FakeScrobbler(ScrobbleTargets.LastFm)
        {
            SubmitResult = ScrobbleResult.TransientFailure
        };
        var flush = new ScrobbleFlushService(ScopeFactory, [lb, lastFm], new SyncBus(), _clock,
            NullLogger<ScrobbleFlushService>.Instance);

        await flush.FlushDueAsync(CancellationToken.None);

        // The ListenBrainz row is gone; the Last.fm row remains, backed off for retry.
        await using var reopened = NewContext();
        var row = Assert.Single(reopened.PendingListens);
        Assert.Equal(ScrobbleTargets.LastFm, row.Target);
        Assert.Equal(1, row.AttemptCount);
    }

    [Fact]
    public async Task Enqueued_listen_survives_into_a_fresh_context()
    {
        var queue = Queue();

        await queue.EnqueueAsync(Listen("Windowlicker"), CancellationToken.None);

        // A brand-new context on the same database — i.e. after a restart — still sees the row.
        await using var reopened = NewContext();
        var row = Assert.Single(reopened.PendingListens);
        Assert.Equal("Windowlicker", row.TrackName);
        Assert.Equal("Artist", row.ArtistName);
        Assert.Equal(Now, row.ListenedAtUtc);
    }

    [Fact]
    public async Task FlushDue_submits_and_removes_accepted_listens()
    {
        var queue = Queue();
        await queue.EnqueueAsync(Listen("A"), CancellationToken.None);
        await queue.EnqueueAsync(Listen("B"), CancellationToken.None);

        var scrobbler = new FakeScrobbler
        {
            SubmitResult = ScrobbleResult.Submitted
        };
        var flushed = await CreateFlush(scrobbler, new SyncBus()).FlushDueAsync(CancellationToken.None);

        Assert.Equal(2, flushed);
        await using var reopened = NewContext();
        Assert.Empty(reopened.PendingListens);
    }

    [Fact]
    public async Task FlushDue_keeps_and_backs_off_on_a_transient_failure()
    {
        var queue = Queue();
        await queue.EnqueueAsync(Listen("A"), CancellationToken.None);
        await queue.EnqueueAsync(Listen("B"), CancellationToken.None);

        var scrobbler = new FakeScrobbler
        {
            SubmitResult = ScrobbleResult.TransientFailure
        };
        var flushed = await CreateFlush(scrobbler, new SyncBus()).FlushDueAsync(CancellationToken.None);

        Assert.Equal(0, flushed);
        Assert.Single(scrobbler.Submitted); // stops at the first failure rather than hammering the rest

        await using var reopened = NewContext();
        var rows = reopened.PendingListens.OrderBy(p => p.Id).ToList();
        Assert.Equal(2, rows.Count); // nothing dropped
        Assert.Equal(1, rows[0].AttemptCount);
        Assert.NotNull(rows[0].NextAttemptUtc);
        Assert.True(rows[0].NextAttemptUtc > Now);
    }

    [Fact]
    public async Task FlushDue_dead_letters_a_permanently_rejected_listen()
    {
        var queue = Queue();
        await queue.EnqueueAsync(Listen("A"), CancellationToken.None);

        var scrobbler = new FakeScrobbler
        {
            SubmitResult = ScrobbleResult.PermanentFailure
        };
        await CreateFlush(scrobbler, new SyncBus()).FlushDueAsync(CancellationToken.None);

        await using var reopened = NewContext();
        Assert.Empty(reopened.PendingListens); // dropped, not retried forever
    }

    [Fact]
    public async Task FlushDue_does_nothing_when_scrobbling_is_inactive()
    {
        var queue = Queue();
        await queue.EnqueueAsync(Listen("A"), CancellationToken.None);

        var scrobbler = new FakeScrobbler();
        var flushed = await CreateFlush(scrobbler, new SyncBus(), false).FlushDueAsync(CancellationToken.None);

        Assert.Equal(0, flushed);
        Assert.Empty(scrobbler.Submitted);
        await using var reopened = NewContext();
        Assert.Single(reopened.PendingListens); // backlog preserved for when it's switched on
    }

    [Fact]
    public async Task FlushDue_skips_a_row_still_within_its_backoff_window()
    {
        // Seed a row directly with a future retry gate.
        await using (var seed = NewContext())
        {
            seed.PendingListens.Add(new PendingListen
            {
                Target = ScrobbleTargets.ListenBrainz,
                TrackName = "A",
                ArtistName = "Artist",
                DurationTicks = TimeSpan.FromMinutes(5).Ticks,
                ListenedAtUtc = Now,
                AttemptCount = 1,
                NextAttemptUtc = Now.AddMinutes(5)
            });
            await seed.SaveChangesAsync();
        }

        var scrobbler = new FakeScrobbler();
        await CreateFlush(scrobbler, new SyncBus()).FlushDueAsync(CancellationToken.None);
        Assert.Empty(scrobbler.Submitted); // not due yet

        _clock.UtcNow = Now.AddMinutes(6); // past the gate
        await CreateFlush(scrobbler, new SyncBus()).FlushDueAsync(CancellationToken.None);
        Assert.Single(scrobbler.Submitted);
    }

    [Fact]
    public async Task Status_request_reports_the_current_pending_count()
    {
        var queue = Queue();
        await queue.EnqueueAsync(Listen("A"), CancellationToken.None);
        await queue.EnqueueAsync(Listen("B"), CancellationToken.None);

        var bus = new SyncBus();
        // Inactive so the background flush pass doesn't drain the rows we're counting.
        var flush = CreateFlush(new FakeScrobbler(), bus, false);
        await flush.StartAsync(CancellationToken.None);

        bus.Publish(new ScrobbleStatusRequestedEvent());

        var status = bus.Published.OfType<ScrobbleFlushStatusEvent>().Single();
        Assert.Equal(2, status.Pending);

        await flush.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task FlushDue_publishes_the_outbox_depth()
    {
        var queue = Queue();
        await queue.EnqueueAsync(Listen("A"), CancellationToken.None);
        await queue.EnqueueAsync(Listen("B"), CancellationToken.None);

        var bus = new SyncBus();
        var scrobbler = new FakeScrobbler
        {
            SubmitResult = ScrobbleResult.TransientFailure
        };
        await CreateFlush(scrobbler, bus).FlushDueAsync(CancellationToken.None);

        var status = Assert.IsType<ScrobbleFlushStatusEvent>(bus.Published.Single());
        Assert.Equal(2, status.Pending);
    }
}