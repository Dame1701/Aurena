// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Aurena.Infrastructure.MessageBus;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.MessageBus;

public class MemoryMessageBusTests
{
    private const int NumberOfThreads = 1000;
    private const int EventsPerThread = 1000;
    private const int TotalExpectedCount = NumberOfThreads * EventsPerThread;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    [Fact]
    public async Task Publish_WhenSubscribe_ShouldHandleConcurrentPublishersCorrectly()
    {
        // Arrange
        var messageBus = new MemoryMessageBus(NullLogger<MemoryMessageBus>.Instance);
        var eventCount = 0;

        messageBus.Subscribe<TestEvent>(_ => { Interlocked.Increment(ref eventCount); });

        // Act
        var tasks = new List<Task>();
        for (var i = 0; i < NumberOfThreads; i++)
        {
            var threadIndex = i;
            tasks.Add(Task.Run(() =>
            {
                for (var eventIndex = 0; eventIndex < EventsPerThread; eventIndex++)
                {
                    messageBus.Publish(new TestEvent
                    {
                        Data = $"Event {threadIndex}-{eventIndex}"
                    });
                }
            }));
        }

        await Task.WhenAll(tasks);
        await WaitUntilAsync(() => Volatile.Read(ref eventCount) == TotalExpectedCount);

        // Assert
        Assert.Equal(TotalExpectedCount, eventCount);
    }

    [Fact]
    public async Task Publish_WhenSubscribeAsync_ShouldHandleConcurrentPublishersCorrectly()
    {
        // Arrange
        var messageBus = new MemoryMessageBus(NullLogger<MemoryMessageBus>.Instance);
        var eventCount = 0;

        messageBus.SubscribeAsync<TestEvent>(async _ =>
        {
            Interlocked.Increment(ref eventCount);
            await Task.Yield();
        });

        // Act
        var tasks = new List<Task>();
        for (var i = 0; i < NumberOfThreads; i++)
        {
            var threadIndex = i;
            tasks.Add(Task.Run(() =>
            {
                for (var eventIndex = 0; eventIndex < EventsPerThread; eventIndex++)
                {
                    messageBus.Publish(new TestEvent
                    {
                        Data = $"Event {threadIndex}-{eventIndex}"
                    });
                }
            }));
        }

        await Task.WhenAll(tasks);
        await WaitUntilAsync(() => Volatile.Read(ref eventCount) == TotalExpectedCount);

        // Assert
        Assert.Equal(TotalExpectedCount, eventCount);
    }

    [Fact]
    public async Task Publish_DeliversEventsToASubscriberInPublishOrder()
    {
        // Arrange — a single subscriber must observe events in the exact order they were published.
        var messageBus = new MemoryMessageBus(NullLogger<MemoryMessageBus>.Instance);
        var recorder = new OrderRecorder();
        messageBus.Subscribe<OrderedEvent>(recorder.Handle);

        // Act
        const int count = 200;
        for (var i = 0; i < count; i++)
        {
            messageBus.Publish(new OrderedEvent(i));
        }

        await WaitUntilAsync(() => recorder.Count == count);

        // Assert
        Assert.Equal(Enumerable.Range(0, count), recorder.Received);
    }

    [Fact]
    public async Task Publish_SlowSubscriber_DoesNotBlockOtherSubscribers()
    {
        // Arrange — a handler stuck on one subscriber must not delay delivery to a different subscriber.
        var messageBus = new MemoryMessageBus(NullLogger<MemoryMessageBus>.Instance);
        var gate = new TaskCompletionSource();
        var slow = new BlockingSubscriber(gate.Task);
        var fast = new FlagSubscriber();

        messageBus.SubscribeAsync<SlowEvent>(slow.HandleAsync);
        messageBus.Subscribe<FastEvent>(fast.Handle);

        // Act
        messageBus.Publish(new SlowEvent());
        messageBus.Publish(new FastEvent());

        await WaitUntilAsync(() => fast.Handled);

        // Assert
        Assert.True(fast.Handled, "fast subscriber should run while the slow one is still blocked");
        Assert.False(slow.Completed, "slow subscriber should still be blocked");

        gate.SetResult();
        await WaitUntilAsync(() => slow.Completed);
    }

    [Fact]
    public async Task Publish_HandlersOnTheSameSubscriber_DoNotOverlap()
    {
        // Arrange — two different event types handled by the SAME instance must be serialised;
        // this is the guarantee that replaces AudioPlayService._trackChangeLock.
        var messageBus = new MemoryMessageBus(NullLogger<MemoryMessageBus>.Instance);
        var probe = new ReentrancyProbe();

        messageBus.SubscribeAsync<EventA>(probe.HandleA);
        messageBus.SubscribeAsync<EventB>(probe.HandleB);

        // Act
        messageBus.Publish(new EventA());
        messageBus.Publish(new EventB());

        await WaitUntilAsync(() => probe.Count == 2);

        // Assert
        Assert.Equal(1, probe.MaxConcurrent);
    }

    [Fact]
    public void PublishSync_SyncHandler_RunsInlineOnTheCallingThread()
    {
        // Arrange
        var messageBus = new MemoryMessageBus(NullLogger<MemoryMessageBus>.Instance);
        var callerThreadId = Environment.CurrentManagedThreadId;
        var handlerThreadId = 0;
        var handled = false;
        messageBus.Subscribe<FastEvent>(_ =>
        {
            handlerThreadId = Environment.CurrentManagedThreadId;
            handled = true;
        });

        // Act
        messageBus.PublishSync(new FastEvent());

        // Assert — ran synchronously, before PublishSync returned, on the caller's own thread.
        Assert.True(handled);
        Assert.Equal(callerThreadId, handlerThreadId);
    }

    [Fact]
    public async Task PublishSync_AsyncHandler_DoesNotBlockTheCaller()
    {
        // Arrange — an async handler parked on a gate must NOT be run sync-over-async by PublishSync.
        var messageBus = new MemoryMessageBus(NullLogger<MemoryMessageBus>.Instance);
        var gate = new TaskCompletionSource();
        var slow = new BlockingSubscriber(gate.Task);
        messageBus.SubscribeAsync<SlowEvent>(slow.HandleAsync);

        // Act — must return immediately even though the handler is still blocked.
        messageBus.PublishSync(new SlowEvent());

        // Assert
        Assert.False(slow.Completed, "PublishSync must not block the caller on an async handler");
        gate.SetResult();
        await WaitUntilAsync(() => slow.Completed);
        Assert.True(slow.Completed, "the async handler should still run, just not on the caller's thread");
    }

    [Fact]
    public async Task Subscriber_OnlyReferencedByTheBus_IsKeptAliveAndStillReceives()
    {
        // The bus holds subscribers strongly: a subscriber the caller no longer references must
        // survive a GC and keep receiving — the behaviour that replaced the old weak keying (and
        // the no-op BindToApplicationLifetime marker it needed).
        var messageBus = new MemoryMessageBus(NullLogger<MemoryMessageBus>.Instance);
        var counter = new Counter();
        var weak = SubscribeWithoutRetaining(messageBus, counter);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.True(weak.IsAlive, "the bus's strong reference must keep the subscriber alive across a GC");

        messageBus.Publish(new FastEvent());
        await WaitUntilAsync(() => counter.Count == 1);
        Assert.Equal(1, counter.Count);
    }

    [Fact]
    public async Task Dispose_StopsTheHandlerFromReceiving()
    {
        // Lifetime is now governed solely by the returned IDisposable: once disposed, the handler is
        // removed and never fires again.
        var messageBus = new MemoryMessageBus(NullLogger<MemoryMessageBus>.Instance);
        var counter = new Counter();
        var subscriber = new CountingSubscriber(counter);
        var subscription = messageBus.Subscribe<FastEvent>(subscriber.Handle);

        messageBus.Publish(new FastEvent());
        await WaitUntilAsync(() => counter.Count == 1);

        subscription.Dispose();
        messageBus.Publish(new FastEvent());
        await Task.Delay(100); // allow any erroneous dispatch to run before asserting the negative

        Assert.Equal(1, counter.Count);
        GC.KeepAlive(subscriber);
    }

    // Subscribes a fresh subscriber the test does NOT retain, returning only a weak handle so the
    // test can prove the bus (not this frame) is what keeps it alive. NoInlining ensures the strong
    // local does not outlive the call on the caller's stack.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference SubscribeWithoutRetaining(MemoryMessageBus messageBus, Counter counter)
    {
        var subscriber = new CountingSubscriber(counter);
        messageBus.Subscribe<FastEvent>(subscriber.Handle); // IDisposable intentionally discarded
        return new WeakReference(subscriber);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var stopwatch = Stopwatch.StartNew();
        while (!condition() && stopwatch.Elapsed < Timeout)
        {
            await Task.Delay(10);
        }
    }

    private class TestEvent
    {
        public string? Data { get; set; }
    }

    private sealed record OrderedEvent(int Sequence);

    private sealed class OrderRecorder
    {
        public List<int> Received { get; } = [];

        public int Count
        {
            get
            {
                lock (Received)
                {
                    return Received.Count;
                }
            }
        }

        public void Handle(OrderedEvent e)
        {
            lock (Received)
            {
                Received.Add(e.Sequence);
            }
        }
    }

    private sealed record SlowEvent;

    private sealed record FastEvent;

    private sealed class BlockingSubscriber(Task gate)
    {
        private volatile bool _completed;
        public bool Completed => _completed;

        public async Task HandleAsync(SlowEvent e)
        {
            await gate;
            _completed = true;
        }
    }

    private sealed class FlagSubscriber
    {
        private volatile bool _handled;
        public bool Handled => _handled;

        public void Handle(FastEvent e)
        {
            _handled = true;
        }
    }

    private sealed class Counter
    {
        private int _count;
        public int Count => Volatile.Read(ref _count);

        public void Increment()
        {
            Interlocked.Increment(ref _count);
        }
    }

    private sealed class CountingSubscriber(Counter counter)
    {
        public void Handle(FastEvent e)
        {
            counter.Increment();
        }
    }

    private sealed record EventA;

    private sealed record EventB;

    private sealed class ReentrancyProbe
    {
        private int _active;
        private int _count;
        private int _maxConcurrent;

        public int Count => Volatile.Read(ref _count);
        public int MaxConcurrent => Volatile.Read(ref _maxConcurrent);

        public Task HandleA(EventA e)
            => RunAsync();

        public Task HandleB(EventB e)
            => RunAsync();

        private async Task RunAsync()
        {
            var active = Interlocked.Increment(ref _active);
            InterlockedMax(ref _maxConcurrent, active);
            await Task.Delay(30);
            Interlocked.Decrement(ref _active);
            Interlocked.Increment(ref _count);
        }

        private static void InterlockedMax(ref int target, int value)
        {
            int seen;
            do
            {
                seen = Volatile.Read(ref target);
                if (value <= seen)
                {
                    return;
                }
            } while (Interlocked.CompareExchange(ref target, value, seen) != seen);
        }
    }
}