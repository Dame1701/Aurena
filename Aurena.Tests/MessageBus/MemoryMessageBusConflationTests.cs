// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Infrastructure.MessageBus;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.MessageBus;

// Pins PublishLatest's "latest wins" contract: while a delivery is still pending on a subscriber's
// queue, a newer publish replaces it instead of queueing behind it. This is what stops a burst of
// rapid user gestures (track changes, collection opens) from being replayed one-by-one once a slow
// handler finally unblocks.
public class MemoryMessageBusConflationTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task PublishLatest_WhenBurstQueuesBehindABlockedHandler_RunsOnlyTheNewest()
    {
        // Arrange
        using var messageBus = new MemoryMessageBus(NullLogger<MemoryMessageBus>.Instance);
        var subscriber = new BlockingSubscriber();
        messageBus.SubscribeAsync<StateSignal>(subscriber.HandleAsync);

        // Act
        messageBus.PublishLatest(new StateSignal("first"));
        await WaitUntilAsync(() => subscriber.Entered.Count == 1);

        messageBus.PublishLatest(new StateSignal("superseded"));
        messageBus.PublishLatest(new StateSignal("newest"));
        subscriber.Release();

        await WaitUntilAsync(() => subscriber.Completed.Count == 2);

        // Assert
        Assert.Equal(["first", "newest"], subscriber.Completed.ToArray());
    }

    [Fact]
    public async Task Publish_WhenBurstQueuesBehindABlockedHandler_ReplaysEveryEvent()
    {
        // Arrange
        using var messageBus = new MemoryMessageBus(NullLogger<MemoryMessageBus>.Instance);
        var subscriber = new BlockingSubscriber();
        messageBus.SubscribeAsync<StateSignal>(subscriber.HandleAsync);

        // Act
        messageBus.Publish(new StateSignal("first"));
        await WaitUntilAsync(() => subscriber.Entered.Count == 1);

        messageBus.Publish(new StateSignal("second"));
        messageBus.Publish(new StateSignal("third"));
        subscriber.Release();

        await WaitUntilAsync(() => subscriber.Completed.Count == 3);

        // Assert
        Assert.Equal(["first", "second", "third"], subscriber.Completed.ToArray());
    }

    [Fact]
    public async Task PublishLatest_WhenNothingIsPending_DeliversEveryEvent()
    {
        // Arrange
        using var messageBus = new MemoryMessageBus(NullLogger<MemoryMessageBus>.Instance);
        var handled = new List<string>();
        messageBus.SubscribeAsync<StateSignal>(e =>
        {
            lock (handled)
            {
                handled.Add(e.Value);
            }

            return Task.CompletedTask;
        });

        // Act
        messageBus.PublishLatest(new StateSignal("one"));
        await WaitUntilAsync(() => CountOf(handled) == 1);
        messageBus.PublishLatest(new StateSignal("two"));
        await WaitUntilAsync(() => CountOf(handled) == 2);

        // Assert
        Assert.Equal(["one", "two"], handled);

        int CountOf(List<string> list)
        {
            lock (list)
            {
                return list.Count;
            }
        }
    }

    [Fact]
    public async Task PublishLatest_WhenTwoEventTypesShareALane_DoesNotConflateAcrossThem()
    {
        // Arrange
        using var messageBus = new MemoryMessageBus(NullLogger<MemoryMessageBus>.Instance);
        var subscriber = new TwoSignalSubscriber();
        messageBus.SubscribeAsync<StateSignal>(subscriber.HandleStateAsync);
        messageBus.SubscribeAsync<OtherSignal>(subscriber.HandleOtherAsync);

        // Act
        messageBus.PublishLatest(new StateSignal("first"));
        await WaitUntilAsync(() => subscriber.Entered.Count == 1);

        messageBus.PublishLatest(new OtherSignal("other"));
        messageBus.PublishLatest(new StateSignal("newest"));
        subscriber.Release();

        await WaitUntilAsync(() => subscriber.Completed.Count == 3);

        // Assert
        Assert.Equal(["first", "other", "newest"], subscriber.Completed.ToArray());
    }

    [Fact]
    public async Task PublishLatest_WhenKeyedByARoutingValue_OnlySupersedesTheSameKey()
    {
        // Arrange
        using var messageBus = new MemoryMessageBus(NullLogger<MemoryMessageBus>.Instance);
        var subscriber = new BlockingSubscriber();
        messageBus.SubscribeAsync<StateSignal>(subscriber.HandleAsync);

        // Act
        messageBus.PublishLatest(new StateSignal("albums-first"), "albums");
        await WaitUntilAsync(() => subscriber.Entered.Count == 1);

        messageBus.PublishLatest(new StateSignal("albums-superseded"), "albums");
        messageBus.PublishLatest(new StateSignal("retro"), "retro");
        messageBus.PublishLatest(new StateSignal("albums-newest"), "albums");
        subscriber.Release();

        await WaitUntilAsync(() => subscriber.Completed.Count == 3);

        // Assert
        Assert.Equal(["albums-first", "albums-newest", "retro"], subscriber.Completed.ToArray());
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(10);
        }

        Assert.Fail("Timed out waiting for the expected bus activity.");
    }

    private sealed record StateSignal(string Value);

    private sealed record OtherSignal(string Value);

    // Blocks inside its first handler until released, so a burst published meanwhile is forced to
    // queue — the backlog this whole feature exists to collapse.
    private sealed class BlockingSubscriber
    {
        private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _entries;

        public ConcurrentList Entered { get; } = new();
        public ConcurrentList Completed { get; } = new();

        public void Release()
        {
            _gate.TrySetResult();
        }

        public async Task HandleAsync(StateSignal e)
        {
            Entered.Add(e.Value);
            if (Interlocked.Increment(ref _entries) == 1)
            {
                await _gate.Task;
            }

            Completed.Add(e.Value);
        }
    }

    // One subscriber instance, so both event types share a single serial lane.
    private sealed class TwoSignalSubscriber
    {
        private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _entries;

        public ConcurrentList Entered { get; } = new();
        public ConcurrentList Completed { get; } = new();

        public void Release()
        {
            _gate.TrySetResult();
        }

        public async Task HandleStateAsync(StateSignal e)
        {
            Entered.Add(e.Value);
            if (Interlocked.Increment(ref _entries) == 1)
            {
                await _gate.Task;
            }

            Completed.Add(e.Value);
        }

        public Task HandleOtherAsync(OtherSignal e)
        {
            Completed.Add(e.Value);
            return Task.CompletedTask;
        }
    }

    public sealed class ConcurrentList
    {
        private readonly List<string> _items = [];

        public int Count
        {
            get
            {
                lock (_items)
                {
                    return _items.Count;
                }
            }
        }

        public void Add(string item)
        {
            lock (_items)
            {
                _items.Add(item);
            }
        }

        public string[] ToArray()
        {
            lock (_items)
            {
                return [.. _items];
            }
        }
    }
}