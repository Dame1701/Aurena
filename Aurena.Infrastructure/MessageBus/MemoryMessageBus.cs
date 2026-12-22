// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Aurena.Core.MessageBus;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure.MessageBus;

public class MemoryMessageBus(ILogger<MemoryMessageBus> logger, IConfiguration? configuration = null)
    : IMemoryMessageBus, IDisposable
{
    // The ActivitySource name the host attaches an OpenTelemetry listener to (gated on the Tracing
    // config toggle, wired in ServiceCollectionExtensions). Public because the concrete consumer is
    // the host's DI in another assembly. Tracing off ⇒ no listener ⇒ StartActivity returns null and
    // the whole instrumentation path is a no-op.
    public const string ActivitySourceName = "Aurena.MessageBus";

    private static readonly ActivitySource ActivitySource = new(ActivitySourceName);

    private readonly CancellationTokenSource _cts = new();

    // Per-subscriber serial executors. Each subscriber instance gets its own FIFO queue so it
    // observes events in publish order and never re-enters its own handlers, while independent
    // subscribers run concurrently. Keyed weakly: a subscriber's dispatcher is collected once the
    // subscriber is — which happens only after its last subscription is disposed and nothing else
    // roots it, because the handler list below holds the subscriber strongly until then.
    private readonly ConditionalWeakTable<object, SerialDispatcher> _dispatchers = new();

    // Per-event-type list of handlers, each holding its subscriber strongly. List mutations are
    // guarded by locking the list itself. A handler lives until its Subscription is disposed.
    private readonly ConcurrentDictionary<Type, List<Handler>> _handlers = new();

    // Stand-in key for static handlers, which have no target instance to serialise on.
    private readonly object _staticHandlerKey = new();

    // Event type names (typeof(T).Name) excluded from tracing — high-frequency Publish events (e.g.
    // MediaEngineTrackPositionChangedEvent, several/sec during playback) whose spans would flood the
    // viewer and evict the interesting traces. Read from Tracing:ExcludedEvents so it can be changed
    // without a rebuild; empty when unconfigured. (PublishSync is untraced regardless.)
    private readonly ImmutableHashSet<string> _untracedEventTypeNames = configuration?.GetSection("Tracing:ExcludedEvents").Get<string[]>()?.ToImmutableHashSet() ?? [];

    public void Dispose()
    {
        _cts.Cancel();
    }

    public IDisposable Subscribe<T>(Action<T> handler) => Add(typeof(T), new Handler(handler));

    public IDisposable Subscribe<T>(Action<T> handler, string subscriberName) => Add(typeof(T), new Handler(handler, subscriberName));

    public IDisposable SubscribeAsync<T>(Func<T, Task> handler) => Add(typeof(T), new Handler(handler));

    public IDisposable SubscribeAsync<T>(Func<T, Task> handler, string subscriberName) => Add(typeof(T), new Handler(handler, subscriberName));

    public void Publish<T>(T domainEvent) where T : class
    {
        PublishCore(domainEvent, null);
    }

    public void PublishLatest<T>(T domainEvent, object? conflationKey = null) where T : class
    {
        // Keyed on the event type, optionally narrowed by the caller's routing value, so conflation
        // never merges two events the subscriber would treat differently.
        PublishCore(domainEvent, conflationKey is null ? typeof(T) : (typeof(T), conflationKey));
    }

    // Runs sync handlers inline on the calling thread (no Task.Run scheduling latency) — the point
    // of PublishSync, used by high-frequency audio callbacks. Async handlers are NEVER run
    // sync-over-async on the caller (deadlock / blocking risk); they are dispatched to their
    // subscriber's serial queue exactly like Publish, so they complete after PublishSync returns.
    // Inline sync handlers bypass the queues, so PublishSync offers no ordering guarantee relative
    // to Publish for those — keep them to subscribers that share no state with Publish.
    public void PublishSync<T>(T domainEvent) where T : class
    {
        if (!TrySnapshot(typeof(T), out var snapshot))
        {
            return;
        }

        // PublishSync is deliberately NOT traced. It is the high-frequency path (audio spectrum /
        // VU levels, scan progress ticks) firing many times a second; emitting a span per call
        // floods the trace viewer and evicts the interesting Publish traces. Only Publish is traced.
        foreach (var handler in snapshot)
        {
            if (_cts.IsCancellationRequested)
            {
                break;
            }

            if (handler.IsAsync)
            {
                DispatcherFor(handler).Enqueue(() => handler.InvokeAsync(domainEvent));
                continue;
            }

            try
            {
                handler.InvokeSync(domainEvent);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Handler execution failed for event type {EventType}", typeof(T).Name);
            }
        }
    }

    // Shared fan-out. When a conflation key is given, each subscriber's queue keeps at most one pending
    // delivery for that key: a newer publish replaces the older one before it runs (see
    // SerialDispatcher.EnqueueLatest). Otherwise every publish is delivered.
    private void PublishCore<T>(T domainEvent, object? conflationKey) where T : class
    {
        if (!TrySnapshot(typeof(T), out var snapshot))
        {
            return;
        }

        // High-frequency events listed in Tracing:ExcludedEvents skip tracing entirely (like
        // PublishSync) so their spans don't flood the viewer; every other event is traced.
        //
        // Open the producer span for this publish (no-op when nothing listens). Its context is
        // captured now and carried onto each subscriber's queue: dispatch hops threads via Task.Run,
        // and the ambient Activity.Current does not survive that hop, so the handler span re-parents
        // to this captured context to keep the whole fan-out on one trace. A handler that publishes
        // in turn nests under its own handler span (that span is Activity.Current while it runs).
        var traced = !_untracedEventTypeNames.Contains(typeof(T).Name);
        using var publishSpan = traced ? StartPublishSpan(typeof(T), snapshot.Length) : null;
        var parentContext = publishSpan?.Context ?? default;

        // Route each handler onto its subscriber's serial queue. Every subscriber observes
        // events in publish order and never re-enters its own handlers; a slow handler only
        // delays its own subscriber's queue, never the rest of the bus.
        foreach (var handler in snapshot)
        {
            var dispatcher = DispatcherFor(handler);
            var work = traced
                ? () => InvokeTracedAsync(handler, domainEvent, typeof(T), parentContext)
                : (Func<Task>)(() => handler.InvokeAsync(domainEvent));

            if (conflationKey is not null)
            {
                // The slot lives in this subscriber's own dispatcher, so conflation is always per
                // subscriber as well as per key.
                dispatcher.EnqueueLatest(conflationKey, work);
            }
            else
            {
                dispatcher.Enqueue(work);
            }
        }
    }

    // Starts the producer-side span for a Publish / PublishSync fan-out. Null when no OpenTelemetry
    // listener is attached (tracing disabled), which keeps the path allocation-free.
    private static Activity? StartPublishSpan(Type eventType, int subscriberCount)
    {
        var span = ActivitySource.StartActivity(eventType.Name, ActivityKind.Producer);
        if (span is not null)
        {
            span.SetTag("messaging.system", "aurena.bus");
            span.SetTag("messaging.operation", "publish");
            span.SetTag("messaging.event_type", eventType.Name);
            span.SetTag("messaging.subscriber_count", subscriberCount);
        }

        return span;
    }

    // Starts the consumer-side span for one subscriber invocation, parented to the captured publish
    // context so an async, thread-hopped handler still lands on the originating trace.
    private static Activity? StartHandlerSpan(Handler handler, Type eventType, ActivityContext parentContext)
    {
        var span = ActivitySource.StartActivity(handler.SubscriberTypeName, ActivityKind.Consumer, parentContext);
        if (span is not null)
        {
            span.SetTag("messaging.operation", "handle");
            span.SetTag("messaging.event_type", eventType.Name);
            span.SetTag("subscriber.type", handler.SubscriberTypeName);
        }

        return span;
    }

    private static void RecordException(Activity? span, Exception ex)
    {
        if (span is null)
        {
            return;
        }

        span.AddException(ex);
        span.SetStatus(ActivityStatusCode.Error, ex.Message);
    }

    // Runs a dispatched (async) handler inside its consumer span. Rethrows so the serial dispatcher's
    // own catch still logs — the span carries the detail when tracing is on, the log is the backstop
    // when it is off.
    private static async Task InvokeTracedAsync(
        Handler handler, object? domainEvent, Type eventType, ActivityContext parentContext)
    {
        using var span = StartHandlerSpan(handler, eventType, parentContext);
        try
        {
            await handler.InvokeAsync(domainEvent);
            span?.SetStatus(ActivityStatusCode.Ok);
        }
        catch (Exception ex)
        {
            RecordException(span, ex);
            throw;
        }
    }

    private IDisposable Add(Type eventType, Handler handler)
    {
        var list = _handlers.GetOrAdd(eventType, _ => []);
        lock (list)
        {
            list.Add(handler);
        }

        return new Subscription(list, handler);
    }

    // Snapshots the live handlers for an event type under the list lock, or returns false when the
    // bus is shutting down or no handler is registered.
    private bool TrySnapshot(Type eventType, [MaybeNullWhen(false)] out Handler[] snapshot)
    {
        snapshot = null;
        if (_cts.IsCancellationRequested || !_handlers.TryGetValue(eventType, out var list))
        {
            return false;
        }

        lock (list)
        {
            if (list.Count == 0)
            {
                return false;
            }

            snapshot = [.. list];
            return true;
        }
    }

    // Returns the serial queue for a handler's subscriber. Static handlers share one queue keyed on
    // a stand-in; instance handlers are keyed on their (strongly held) subscriber.
    private SerialDispatcher DispatcherFor(Handler handler)
    {
        var key = handler.IsStatic ? _staticHandlerKey : handler.TargetInstance!;
        return _dispatchers.GetValue(key, _ => new SerialDispatcher(_cts.Token, logger));
    }

    // A single-consumer FIFO queue for one subscriber. The pump is started on demand: the
    // first enqueue while idle spins up one Task.Run that drains to empty and then exits, so
    // there are no parked tasks and bursts cost one Task.Run rather than one per publish.
    private sealed class SerialDispatcher(CancellationToken shutdown, ILogger logger)
    {
        private readonly Lock _gate = new();

        // Conflation slots for EnqueueLatest, one per key (the event type). Holds at most one
        // pending work item per key: a newer publish overwrites the older one before it ever runs.
        private readonly Dictionary<object, Func<Task>> _latest = [];
        private readonly Queue<Func<Task>> _queue = new();
        private bool _draining;

        public void Enqueue(Func<Task> work)
        {
            EnqueueCore(work);
        }

        /// <summary>
        ///     Enqueues work that supersedes any not-yet-run work with the same <paramref name="key" /> — a
        ///     "latest wins" publish. A burst therefore costs one execution (of the newest value) instead of one
        ///     per publish.
        ///     <para>
        ///         A token is enqueued on the FIFO for every call, so this event type keeps its position relative
        ///         to the other event types sharing this subscriber's lane. The first token reached runs the
        ///         newest work available at that moment; the superseded tokens find the slot empty and are no-ops.
        ///         The consequence worth knowing: the newest value takes effect at the <i>earliest</i> queued
        ///         position, not the latest — so a burst is collapsed forwards, not deferred.
        ///     </para>
        /// </summary>
        public void EnqueueLatest(object key, Func<Task> work)
        {
            lock (_gate)
            {
                _latest[key] = work;
            }

            EnqueueCore(() => RunLatest(key));
        }

        private void EnqueueCore(Func<Task> work)
        {
            lock (_gate)
            {
                _queue.Enqueue(work);
                if (_draining)
                {
                    return;
                }

                _draining = true;
            }

            _ = Task.Run(DrainAsync, shutdown);
        }

        // Runs the newest work pending for this key, if this token is the one that got there first.
        // A superseded token finds the slot already emptied and does nothing.
        private Task RunLatest(object key)
        {
            Func<Task>? work;
            lock (_gate)
            {
                if (!_latest.Remove(key, out work))
                {
                    return Task.CompletedTask;
                }
            }

            return work();
        }

        private async Task DrainAsync()
        {
            while (TryTakeNext(out var work))
            {
                try
                {
                    await work();
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Message bus handler execution failed");
                }
            }
        }

        // Takes the next item, or marks the pump idle and returns false when the queue is drained
        // (or shutting down). The idle flag is flipped under the SAME lock as the emptiness check,
        // so a concurrent Enqueue either sees a running pump or starts a new one — work is never
        // stranded.
        private bool TryTakeNext([MaybeNullWhen(false)] out Func<Task> work)
        {
            lock (_gate)
            {
                if (shutdown.IsCancellationRequested || _queue.Count == 0)
                {
                    _draining = false;
                    work = null;
                    return false;
                }

                work = _queue.Dequeue();
                return true;
            }
        }
    }

    private sealed class Handler
    {
        // Compiled delegate: (instance, arg) => handler(arg) [or handler.Method(instance, arg)]
        // Compiled once at registration time — no reflection in the hot path.
        private readonly Func<object?, object?, Task> _invoke;
        private volatile bool _cancelled;

        public Handler(Delegate action, string? subscriberName = null)
        {
            var method = action.Method;
            IsStatic = method.IsStatic;
            TargetInstance = IsStatic ? null : action.Target;
            IsAsync = method.ReturnType == typeof(Task);
            SubscriberTypeName = string.IsNullOrEmpty(subscriberName)
                ? ResolveSubscriberName(method, action.Target, IsStatic)
                : subscriberName;
            _invoke = Compile(method);
        }

        // Display name for this subscriber on a trace span — the caller-supplied hint if given, else
        // resolved from the delegate (see ResolveSubscriberName).
        public string SubscriberTypeName { get; }

        // True for static handlers, which have no instance to serialise against.
        public bool IsStatic { get; }

        // True for handlers registered via SubscribeAsync (return Task). Used so PublishSync can
        // dispatch these instead of blocking the caller on their completion.
        public bool IsAsync { get; }

        // The subscriber instance, or null for static handlers. Held strongly for the handler's life.
        public object? TargetInstance { get; }

        // Names the subscriber for a trace span when no explicit hint was supplied. A method-group
        // handler's target/declaring type is the real subscriber — use it directly. A lambda handler's
        // is a compiler-generated closure (<>c, <>c__DisplayClassN…) nested inside the class the lambda
        // was written in, so walk out through any generated nesting to that first real enclosing type;
        // otherwise the span would read "<>c__DisplayClass15_0" instead of the owner. (ViewModelBase
        // subscriptions pass an explicit hint because their wrapper lambda lives in ViewModelBase, not
        // the concrete ViewModel the walk-out would otherwise stop at.)
        private static string ResolveSubscriberName(MethodInfo method, object? target, bool isStatic)
        {
            var type = isStatic ? method.DeclaringType : target?.GetType();
            while (type is not null && type.Name.StartsWith('<'))
            {
                type = type.DeclaringType;
            }

            return type?.Name ?? "unknown";
        }

        // Called by Subscription.Dispose so that any snapshot already in-flight skips this handler.
        public void Cancel()
        {
            _cancelled = true;
        }

        public Task InvokeAsync(object? parameter)
            => _cancelled ? Task.CompletedTask : _invoke(TargetInstance, parameter);

        // Runs a sync handler to completion on the calling thread. The compiled delegate executes
        // the handler body and returns a completed Task, so there is nothing to await.
        public void InvokeSync(object? parameter)
        {
            if (!_cancelled)
            {
                _invoke(TargetInstance, parameter);
            }
        }

        /// <summary>
        ///     Builds a compiled <c>(object? instance, object? arg) => Task</c> delegate for
        ///     <paramref name="method" />.  For sync handlers the body calls the method then
        ///     returns <see cref="Task.CompletedTask" />; for async handlers it returns the
        ///     <see cref="Task" /> the method produces.  Compiled once per registration.
        /// </summary>
        private static Func<object?, object?, Task> Compile(MethodInfo method)
        {
            var parameters = method.GetParameters();
            if (parameters.Length != 1)
            {
                throw new ArgumentException(
                    $@"Handler '{method.Name}' must have exactly one parameter but has {parameters.Length}.",
                    nameof(method));
            }

            var instanceParam = Expression.Parameter(typeof(object), "instance");
            var argParam = Expression.Parameter(typeof(object), "arg");

            var typedArg = Expression.Convert(argParam, parameters[0].ParameterType);

            MethodCallExpression call;
            if (method.IsStatic)
            {
                call = Expression.Call(method, typedArg);
            }
            else
            {
                var typedInstance = Expression.Convert(instanceParam, method.DeclaringType!);
                call = Expression.Call(typedInstance, method, typedArg);
            }

            Expression body = method.ReturnType == typeof(Task)
                ? call
                : Expression.Block(call, Expression.Constant(Task.CompletedTask));

            return Expression.Lambda<Func<object?, object?, Task>>(body, instanceParam, argParam)
                .Compile();
        }
    }

    private sealed class Subscription(List<Handler> list, Handler handler) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            // Cancel first so any snapshot already in-flight skips this handler,
            // then remove from the list so future publishes don't include it.
            handler.Cancel();
            lock (list)
            {
                list.Remove(handler);
            }
        }
    }
}