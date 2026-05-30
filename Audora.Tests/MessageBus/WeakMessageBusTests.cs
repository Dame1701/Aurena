using System.Diagnostics;
using Audora.Infrastructure.MessageBus;
using Microsoft.Extensions.Logging.Abstractions;

namespace Audora.Tests.MessageBus;

public class WeakMemoryMessageBusTests
{
    private const int NumberOfThreads = 1000;
    private const int EventsPerThread = 1000;
    private const int TotalExpectedCount = NumberOfThreads * EventsPerThread;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    [Fact]
    public async Task Publish_WhenSubscribe_ShouldHandleConcurrentPublishersCorrectly()
    {
        // Arrange
        var messageBus = new WeakMemoryMessageBus(NullLogger<WeakMemoryMessageBus>.Instance);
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
                    messageBus.Publish(new TestEvent { Data = $"Event {threadIndex}-{eventIndex}" });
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
        var messageBus = new WeakMemoryMessageBus(NullLogger<WeakMemoryMessageBus>.Instance);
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
                    messageBus.Publish(new TestEvent { Data = $"Event {threadIndex}-{eventIndex}" });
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
        var messageBus = new WeakMemoryMessageBus(NullLogger<WeakMemoryMessageBus>.Instance);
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
        var messageBus = new WeakMemoryMessageBus(NullLogger<WeakMemoryMessageBus>.Instance);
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
        var messageBus = new WeakMemoryMessageBus(NullLogger<WeakMemoryMessageBus>.Instance);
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
        {
            return RunAsync();
        }

        public Task HandleB(EventB e)
        {
            return RunAsync();
        }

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
            }
            while (Interlocked.CompareExchange(ref target, value, seen) != seen);
        }
    }
}
