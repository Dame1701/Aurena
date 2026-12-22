// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using Aurena.Core.MessageBus;
using Aurena.Infrastructure.MessageBus;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.MessageBus;

// Verifies the bus emits an OpenTelemetry trace per publish: a producer span for the Publish, a
// consumer span per subscriber parented to it (correlation + causation), a nested producer span
// when a handler publishes in turn, and an error-status span carrying the exception when a handler
// throws. Spans are captured through an in-process ActivityListener on the bus's ActivitySource.
public class MemoryMessageBusTracingTests
{
    // Spans are produced only after the bus dispatches each handler onto a Task.Run drain, so the
    // poll below is racing ThreadPool scheduling. Under a full CI build (every test project plus the
    // agent competing for threads) that first Task.Run can be delayed several seconds, so the window
    // must be generous — matches the 60s used by the sibling MemoryMessageBusTests for the same path.
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    [Fact]
    public async Task Publish_RecordsConsumerSpanPerSubscriber_ParentedToPublishSpan()
    {
        using var capture = new SpanCapture(nameof(TraceEvent));
        var bus = new MemoryMessageBus(NullLogger<MemoryMessageBus>.Instance);
        bus.SubscribeAsync<TraceEvent>(new RecordingSubscriber().HandleAsync);
        bus.SubscribeAsync<TraceEvent>(new RecordingSubscriber().HandleAsync);

        bus.Publish(new TraceEvent());

        await capture.WaitForConsumerCountAsync(2);

        var publishSpan = capture.Single(ActivityKind.Producer);
        var handlerSpans = capture.OfKind(ActivityKind.Consumer);
        Assert.Equal(2, handlerSpans.Count);
        Assert.All(handlerSpans, span => Assert.Equal(publishSpan.SpanId, span.ParentSpanId));
        Assert.All(handlerSpans, span => Assert.Equal(publishSpan.TraceId, span.TraceId));
    }

    [Fact]
    public async Task Publish_WhenHandlerPublishes_NestsDownstreamPublishUnderHandlerSpan()
    {
        using var capture = new SpanCapture(nameof(OuterEvent), nameof(InnerEvent));
        var bus = new MemoryMessageBus(NullLogger<MemoryMessageBus>.Instance);

        // Outer handler republishes an inner event — the classic causation chain (skip → track change).
        bus.SubscribeAsync<OuterEvent>(_ =>
        {
            bus.Publish(new InnerEvent());
            return Task.CompletedTask;
        });
        bus.SubscribeAsync<InnerEvent>(new RecordingSubscriber().HandleAsync);

        bus.Publish(new OuterEvent());

        await capture.WaitForAsync(() =>
            capture.OfKind(ActivityKind.Producer).Any(a => a.DisplayName == nameof(InnerEvent)));

        var outerPublish = capture.Single(ActivityKind.Producer, nameof(OuterEvent));
        var outerHandler = Assert.Single(
            capture.OfKind(ActivityKind.Consumer), a => a.ParentSpanId == outerPublish.SpanId);
        var innerPublish = capture.Single(ActivityKind.Producer, nameof(InnerEvent));

        // The nested publish must hang off the handler that caused it, all on one trace.
        Assert.Equal(outerHandler.SpanId, innerPublish.ParentSpanId);
        Assert.Equal(outerPublish.TraceId, innerPublish.TraceId);
    }

    [Fact]
    public async Task Publish_WhenSubscriberNameHintGiven_NamesConsumerSpanByHint_NotClosureType()
    {
        using var capture = new SpanCapture(nameof(TraceEvent));
        var bus = new MemoryMessageBus(NullLogger<MemoryMessageBus>.Instance);

        // A capturing lambda: its delegate Target is a compiler-generated closure (<>c__DisplayClass…),
        // so without the hint the consumer span would be named after that closure instead of the owner.
        var received = 0;
        bus.Subscribe<TraceEvent>(_ => received++, "NowPlayingViewModel");

        bus.Publish(new TraceEvent());

        await capture.WaitForConsumerCountAsync(1);

        var handlerSpan = capture.Single(ActivityKind.Consumer);
        Assert.Equal("NowPlayingViewModel", handlerSpan.DisplayName);
        Assert.Equal("NowPlayingViewModel", handlerSpan.GetTagItem("subscriber.type"));
        Assert.DoesNotContain("DisplayClass", handlerSpan.DisplayName);
    }

    [Fact]
    public async Task Publish_WhenSubscriberIsCapturingLambda_NamesConsumerSpanByEnclosingType_NotClosure()
    {
        using var capture = new SpanCapture(nameof(TraceEvent));
        var bus = new MemoryMessageBus(NullLogger<MemoryMessageBus>.Instance);

        // A direct lambda subscription (no explicit hint): its delegate target is a compiler-generated
        // closure nested in LambdaSubscriber, so the span must resolve out to the enclosing type.
        new LambdaSubscriber().Subscribe(bus);

        bus.Publish(new TraceEvent());

        await capture.WaitForConsumerCountAsync(1);

        var handlerSpan = capture.Single(ActivityKind.Consumer);
        Assert.Equal(nameof(LambdaSubscriber), handlerSpan.DisplayName);
        Assert.DoesNotContain("DisplayClass", handlerSpan.DisplayName);
        Assert.Equal(nameof(LambdaSubscriber), handlerSpan.GetTagItem("subscriber.type"));
    }

    [Fact]
    public async Task Publish_WhenHandlerThrows_RecordsErrorSpanWithException()
    {
        using var capture = new SpanCapture(nameof(TraceEvent));
        var bus = new MemoryMessageBus(NullLogger<MemoryMessageBus>.Instance);
        bus.SubscribeAsync<TraceEvent>(_ => throw new InvalidOperationException("boom"));

        bus.Publish(new TraceEvent());

        await capture.WaitForConsumerCountAsync(1);

        var handlerSpan = capture.Single(ActivityKind.Consumer);
        Assert.Equal(ActivityStatusCode.Error, handlerSpan.Status);
        Assert.Contains("boom", handlerSpan.StatusDescription);
        Assert.Contains(handlerSpan.Events, e => e.Name == "exception");
    }

    [Fact]
    public async Task PublishSync_DoesNotEmitSpans_ToAvoidHighFrequencyFlood()
    {
        using var capture = new SpanCapture(nameof(SyncEvent));
        var bus = new MemoryMessageBus(NullLogger<MemoryMessageBus>.Instance);
        var asyncHandled = new TaskCompletionSource();
        bus.Subscribe<SyncEvent>(_ => { }); // sync handler runs inline
        bus.SubscribeAsync<SyncEvent>(_ =>
        {
            asyncHandled.TrySetResult();
            return Task.CompletedTask;
        }); // async handler is dispatched to its queue

        bus.PublishSync(new SyncEvent());

        // PublishSync is the high-frequency path (audio spectrum, scan ticks); tracing it floods the
        // viewer and evicts the interesting traces, so it is deliberately untraced — no producer span
        // and no consumer span for either the inline sync handler or the dispatched async one.
        await asyncHandled.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Task.Delay(50); // let any (erroneous) span stop and be recorded before asserting the negative

        Assert.Empty(capture.OfKind(ActivityKind.Producer));
        Assert.Empty(capture.OfKind(ActivityKind.Consumer));
    }

    [Fact]
    public async Task Publish_WhenEventTypeInExcludedList_EmitsNoSpans()
    {
        using var capture = new SpanCapture(nameof(TraceEvent));
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Tracing:ExcludedEvents:0"] = nameof(TraceEvent)
            })
            .Build();
        var bus = new MemoryMessageBus(NullLogger<MemoryMessageBus>.Instance, configuration);
        var handled = new TaskCompletionSource();
        bus.SubscribeAsync<TraceEvent>(_ =>
        {
            handled.TrySetResult();
            return Task.CompletedTask;
        });

        bus.Publish(new TraceEvent());

        // An excluded event is still delivered normally, it just isn't traced — no producer span and
        // no consumer span, so the high-frequency flood never reaches the viewer.
        await handled.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Task.Delay(50); // let any (erroneous) span stop and be recorded before asserting the negative

        Assert.Empty(capture.OfKind(ActivityKind.Producer));
        Assert.Empty(capture.OfKind(ActivityKind.Consumer));
    }

    private sealed record TraceEvent;

    private sealed record OuterEvent;

    private sealed record InnerEvent;

    private sealed record SyncEvent;

    private sealed class RecordingSubscriber
    {
        public Task HandleAsync(object e) => Task.CompletedTask;
    }

    // Subscribes with a lambda that captures a LOCAL variable — that is what forces the compiler to
    // emit a display-class closure (a `this`-only lambda compiles to an instance method with no
    // closure), giving the delegate target a <>c__DisplayClass type nested in this class. This is the
    // case the enclosing-type walk-out has to resolve back to the owner.
    private sealed class LambdaSubscriber
    {
        public int Received { get; private set; }

        public void Subscribe(IMemoryMessageBus bus)
        {
            var increment = 1;
            bus.Subscribe<TraceEvent>(_ => Received += increment);
        }
    }

    // Collects stopped activities from the bus's ActivitySource for the duration of a test. The
    // ActivitySource is process-global, so other tests publishing concurrently would leak into the
    // capture; scoping to this test's own event types (via the messaging.event_type tag every span
    // carries) keeps it isolated.
    private sealed class SpanCapture : IDisposable
    {
        private readonly List<Activity> _activities = [];
        private readonly HashSet<string> _eventTypes;
        private readonly ActivityListener _listener;

        public SpanCapture(params string[] eventTypes)
        {
            _eventTypes = [.. eventTypes];
            _listener = new ActivityListener
            {
                ShouldListenTo = source => source.Name == MemoryMessageBus.ActivitySourceName,
                Sample = (ref _) =>
                    ActivitySamplingResult.AllDataAndRecorded,
                ActivityStopped = activity =>
                {
                    if (activity.GetTagItem("messaging.event_type") is not string type || !_eventTypes.Contains(type))
                    {
                        return;
                    }

                    lock (_activities)
                    {
                        _activities.Add(activity);
                    }
                }
            };
            ActivitySource.AddActivityListener(_listener);
        }

        public void Dispose() => _listener.Dispose();

        public IReadOnlyList<Activity> OfKind(ActivityKind kind)
        {
            lock (_activities)
            {
                return _activities.Where(a => a.Kind == kind).ToList();
            }
        }

        public Activity Single(ActivityKind kind) => Assert.Single(OfKind(kind));

        public Activity Single(ActivityKind kind, string displayName)
        {
            lock (_activities)
            {
                return _activities.Single(a => a.Kind == kind && a.DisplayName == displayName);
            }
        }

        public Task WaitForConsumerCountAsync(int count)
            => WaitForAsync(() => OfKind(ActivityKind.Consumer).Count >= count);

        public async Task WaitForAsync(Func<bool> condition)
        {
            var stopwatch = Stopwatch.StartNew();
            while (!condition() && stopwatch.Elapsed < Timeout)
            {
                await Task.Delay(10);
            }
        }
    }
}