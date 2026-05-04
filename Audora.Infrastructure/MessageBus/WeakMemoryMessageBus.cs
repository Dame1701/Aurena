using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using Audora.Core.MessageBus;
using Microsoft.Extensions.Logging;

namespace Audora.Infrastructure.MessageBus;

public class WeakMemoryMessageBus(ILogger<WeakMemoryMessageBus> logger) : IMemoryMessageBus, IDisposable
{
    private readonly CancellationTokenSource _cts = new();

    // Per-event-type list of handlers. List mutations are guarded by locking the list itself.
    private readonly ConcurrentDictionary<Type, List<WeakAction>> _handlers = new();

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

        // One Task.Run for the whole publish — handlers run sequentially inside it.
        // The token prevents the task from starting after Dispose(); the per-handler
        // cancellation check stops mid-run iteration if shutdown occurs while executing.
        _ = Task.Run(async () =>
        {
            foreach (var handler in snapshot)
            {
                if (_cts.IsCancellationRequested)
                {
                    break;
                }

                try
                {
                    await handler.InvokeAsync(domainEvent);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Handler execution failed for event type {EventType}", typeof(T).Name);
                }
            }
        }, _cts.Token);
    }

    // Invokes handlers synchronously on the calling thread. Only use for fast, non-blocking
    // handlers (e.g. high-frequency audio callbacks) where Task.Run scheduling latency matters.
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

            try
            {
                handler.InvokeAsync(domainEvent).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Handler execution failed for event type {EventType}", typeof(T).Name);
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

            _invoke = Compile(method);
        }

        public bool IsAlive => _target == null || _target.IsAlive;

        // Called by Subscription.Dispose so that any snapshot already in-flight skips this handler.
        public void Cancel()
        {
            _cancelled = true;
        }

        public Task InvokeAsync(object? parameter)
        {
            if (_cancelled)
            {
                return Task.CompletedTask;
            }

            if (_target is { IsAlive: false })
            {
                return Task.CompletedTask;
            }

            var instance = _target?.Target;
            if (_target != null && instance == null)
            {
                return Task.CompletedTask;
            }

            return _invoke(instance, parameter);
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