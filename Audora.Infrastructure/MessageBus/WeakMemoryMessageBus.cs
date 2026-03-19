using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using Audora.Core.MessageBus;

namespace Audora.Infrastructure.MessageBus;

public class WeakMemoryMessageBus : IMemoryMessageBus
{
    // Per-event-type list of handlers. List mutations are guarded by locking the list itself.
    private readonly ConcurrentDictionary<Type, List<WeakAction>> _handlers = new();

    public void Subscribe<T>(Action<T> handler)
    {
        var list = _handlers.GetOrAdd(typeof(T), _ => []);
        lock (list)
        {
            list.Add(new WeakAction(handler));
        }
    }

    public void SubscribeAsync<T>(Func<T, Task> handler)
    {
        var list = _handlers.GetOrAdd(typeof(T), _ => []);
        lock (list)
        {
            list.Add(new WeakAction(handler));
        }
    }

    public void Publish<T>(T domainEvent) where T : class
    {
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
        _ = Task.Run(async () =>
        {
            foreach (var handler in snapshot)
            {
                try
                {
                    await handler.InvokeAsync(domainEvent);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[ERROR] Handler execution failed: {ex}");
                }
            }
        });
    }

    private sealed class WeakAction
    {
        private readonly bool _isAsync;
        private readonly MethodInfo _method;
        private readonly WeakReference? _target;

        public WeakAction(Delegate action)
        {
            _method = action.Method;
            _isAsync = _method.ReturnType == typeof(Task);
            if (!_method.IsStatic)
            {
                _target = new WeakReference(action.Target!);
            }
        }

        public bool IsAlive => _target == null || _target.IsAlive;

        public Task InvokeAsync(object? parameter)
        {
            if (_target is { IsAlive: false })
            {
                return Task.CompletedTask;
            }

            var instance = _target?.Target;
            if (!_method.IsStatic && instance == null)
            {
                return Task.CompletedTask;
            }

            var result = _method.Invoke(instance, [parameter]);

            if (_isAsync && result is Task task)
            {
                return task;
            }

            return Task.CompletedTask;
        }
    }
}