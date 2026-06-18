using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Aurena.Core.MessageBus;
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure.MessageBus;

public class MemoryMessageBus(ILogger<MemoryMessageBus> logger) : IMemoryMessageBus, IDisposable
{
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

    public void Dispose()
    {
        _cts.Cancel();
    }

    public IDisposable Subscribe<T>(Action<T> handler)
    {
        return Add(typeof(T), new Handler(handler));
    }

    public IDisposable SubscribeAsync<T>(Func<T, Task> handler)
    {
        return Add(typeof(T), new Handler(handler));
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

    public void Publish<T>(T domainEvent) where T : class
    {
        if (!TrySnapshot(typeof(T), out var snapshot))
        {
            return;
        }

        // Route each handler onto its subscriber's serial queue. Every subscriber observes
        // events in publish order and never re-enters its own handlers; a slow handler only
        // delays its own subscriber's queue, never the rest of the bus.
        foreach (var handler in snapshot)
        {
            DispatcherFor(handler).Enqueue(() => handler.InvokeAsync(domainEvent));
        }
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
        private readonly Queue<Func<Task>> _queue = new();
        private bool _draining;

        public void Enqueue(Func<Task> work)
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
        private readonly object? _target; // strongly held; null for static handlers
        private volatile bool _cancelled;

        public Handler(Delegate action)
        {
            var method = action.Method;
            IsStatic = method.IsStatic;
            _target = IsStatic ? null : action.Target;
            IsAsync = method.ReturnType == typeof(Task);
            _invoke = Compile(method);
        }

        // True for static handlers, which have no instance to serialise against.
        public bool IsStatic { get; }

        // True for handlers registered via SubscribeAsync (return Task). Used so PublishSync can
        // dispatch these instead of blocking the caller on their completion.
        public bool IsAsync { get; }

        // The subscriber instance, or null for static handlers. Held strongly for the handler's life.
        public object? TargetInstance => _target;

        // Called by Subscription.Dispose so that any snapshot already in-flight skips this handler.
        public void Cancel()
        {
            _cancelled = true;
        }

        public Task InvokeAsync(object? parameter)
        {
            return _cancelled ? Task.CompletedTask : _invoke(_target, parameter);
        }

        // Runs a sync handler to completion on the calling thread. The compiled delegate executes
        // the handler body and returns a completed Task, so there is nothing to await.
        public void InvokeSync(object? parameter)
        {
            if (!_cancelled)
            {
                _invoke(_target, parameter);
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
                    $"Handler '{method.Name}' must have exactly one parameter but has {parameters.Length}.",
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
