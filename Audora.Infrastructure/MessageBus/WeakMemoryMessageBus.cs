using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Audora.Core.MessageBus;
using Microsoft.Extensions.Logging;

namespace Audora.Infrastructure.MessageBus;

public class WeakMemoryMessageBus(ILogger<WeakMemoryMessageBus> logger) : IMemoryMessageBus, IDisposable
{
    private readonly CancellationTokenSource _cts = new();

    // Per-target serial executors. Each subscriber instance gets its own FIFO queue so it
    // observes events in publish order and never re-enters its own handlers, while independent
    // subscribers run concurrently. Keyed weakly so a dispatcher is collected with its subscriber.
    private readonly ConditionalWeakTable<object, SerialDispatcher> _dispatchers = new();

    // Per-event-type list of handlers. List mutations are guarded by locking the list itself.
    private readonly ConcurrentDictionary<Type, List<WeakAction>> _handlers = new();

    // Stand-in key for static handlers, which have no target instance to weakly key on.
    private readonly object _staticHandlerKey = new();

    public void Dispose()
    {
        _cts.Cancel();
    }

    public IDisposable Subscribe<T>(Action<T> handler)
    {
        var list = _handlers.GetOrAdd(typeof(T), _ => []);
        var action = new WeakAction(handler);
        lock (list)
        {
            list.Add(action);
        }

        return new Subscription(list, action);
    }

    public IDisposable SubscribeAsync<T>(Func<T, Task> handler)
    {
        var list = _handlers.GetOrAdd(typeof(T), _ => []);
        var action = new WeakAction(handler);
        lock (list)
        {
            list.Add(action);
        }

        return new Subscription(list, action);
    }

    public void Publish<T>(T domainEvent) where T : class
    {
        if (_cts.IsCancellationRequested)
        {
            return;
        }

        if (!_handlers.TryGetValue(typeof(T), out var handlerList))
        {
            return;
        }

        // Snapshot alive handlers and evict dead ones in one pass under the lock.
        WeakAction[] snapshot;
        lock (handlerList)
        {
            handlerList.RemoveAll(h => !h.IsAlive);
            if (handlerList.Count == 0)
            {
                return;
            }

            snapshot = [.. handlerList];
        }

        // Route each handler onto its subscriber's serial queue. Every subscriber observes
        // events in publish order and never re-enters its own handlers; a slow handler only
        // delays its own subscriber's queue, never the rest of the bus.
        foreach (var handler in snapshot)
        {
            DispatcherFor(handler)?.Enqueue(() => handler.InvokeAsync(domainEvent));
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
        if (_cts.IsCancellationRequested)
        {
            return;
        }

        if (!_handlers.TryGetValue(typeof(T), out var handlerList))
        {
            return;
        }

        WeakAction[] snapshot;
        lock (handlerList)
        {
            handlerList.RemoveAll(h => !h.IsAlive);
            if (handlerList.Count == 0)
            {
                return;
            }

            snapshot = [.. handlerList];
        }

        foreach (var handler in snapshot)
        {
            if (_cts.IsCancellationRequested)
            {
                break;
            }

            if (handler.IsAsync)
            {
                DispatcherFor(handler)?.Enqueue(() => handler.InvokeAsync(domainEvent));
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

    // Returns the serial queue for a handler's subscriber, or null if the target was
    // collected between snapshot and dispatch (the handler is dead and is skipped).
    private SerialDispatcher? DispatcherFor(WeakAction handler)
    {
        if (handler.IsStatic)
        {
            return _dispatchers.GetValue(_staticHandlerKey, _ => new SerialDispatcher(_cts.Token, logger));
        }

        var target = handler.TargetInstance;
        return target is null
            ? null
            : _dispatchers.GetValue(target, _ => new SerialDispatcher(_cts.Token, logger));
    }

    // A single-consumer FIFO queue for one subscriber. The pump is started on demand: the
    // first enqueue while idle spins up one Task.Run that drains to empty and then exits, so
    // there are no parked tasks and bursts cost one Task.Run rather than one per publish.
    private sealed class SerialDispatcher(CancellationToken shutdown, ILogger logger)
    {
        private readonly object _gate = new();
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

    private sealed class WeakAction
    {
        // Compiled delegate: (instance, arg) => handler(arg) [or handler.Method(instance, arg)]
        // Compiled once at registration time — no reflection in the hot path.
        private readonly Func<object?, object?, Task> _invoke;
        private readonly WeakReference? _target;
        private volatile bool _cancelled;

        public WeakAction(Delegate action)
        {
            var method = action.Method;
            if (!method.IsStatic)
            {
                _target = new WeakReference(action.Target!);
            }

            IsAsync = method.ReturnType == typeof(Task);
            _invoke = Compile(method);
        }

        public bool IsAlive => _target == null || _target.IsAlive;

        // True for static handlers, which have no instance to serialise against.
        public bool IsStatic => _target == null;

        // True for handlers registered via SubscribeAsync (return Task). Used so PublishSync can
        // dispatch these instead of blocking the caller on their completion.
        public bool IsAsync { get; }

        // The live subscriber instance, or null if it has been collected.
        public object? TargetInstance => _target?.Target;

        // Called by Subscription.Dispose so that any snapshot already in-flight skips this handler.
        public void Cancel()
        {
            _cancelled = true;
        }

        public Task InvokeAsync(object? parameter)
        {
            return TryResolveTarget(out var instance) ? _invoke(instance, parameter) : Task.CompletedTask;
        }

        // Runs a sync handler to completion on the calling thread. The compiled delegate executes
        // the handler body and returns a completed Task, so there is nothing to await.
        public void InvokeSync(object? parameter)
        {
            if (TryResolveTarget(out var instance))
            {
                _invoke(instance, parameter);
            }
        }

        // Resolves the live target instance, or returns false if the handler was cancelled or its
        // subscriber has been collected. For static handlers there is no instance (returns true,
        // instance null).
        private bool TryResolveTarget(out object? instance)
        {
            instance = null;
            if (_cancelled || _target is { IsAlive: false })
            {
                return false;
            }

            instance = _target?.Target;
            return _target == null || instance != null;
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

    private sealed class Subscription(List<WeakAction> list, WeakAction action) : IDisposable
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
            action.Cancel();
            lock (list)
            {
                list.Remove(action);
            }
        }
    }
}