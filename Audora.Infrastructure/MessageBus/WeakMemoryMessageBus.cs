using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using Audora.Core.MessageBus;
using Audora.Core.Serializers;

namespace Audora.Infrastructure.MessageBus;

public class WeakMemoryMessageBus(IMessageSerializer<byte[]> serializer) : IMemoryMessageBus
{
    private readonly ConcurrentDictionary<Type, ConcurrentBag<WeakAction>> _handlers = new();

    public void Subscribe<T>(Action<T> handler)
    {
        var eventType = typeof(T);
        _handlers.AddOrUpdate(eventType, _ => [new WeakAction(handler)], (_, existingHandlers) =>
        {
            existingHandlers.Add(new WeakAction(handler));
            return existingHandlers;
        });
    }

    public void SubscribeAsync<T>(Func<T, Task> handler)
    {
        var eventType = typeof(T);
        _handlers.AddOrUpdate(eventType, _ => [new WeakAction(handler)], (_, existingHandlers) =>
        {
            existingHandlers.Add(new WeakAction(handler));
            return existingHandlers;
        });
    }

    public void Publish<T>(T domainEvent) where T : class
    {
        if (!_handlers.TryGetValue(typeof(T), out var eventHandlers))
        {
            return;
        }

        var aliveHandlers = eventHandlers.ToList()
            .Where(handler => handler.IsAlive)
            .ToList();

        if (aliveHandlers.Count == 0)
        {
            return;
        }

        T? deserializedEvent;
        try
        {
            var serializedDomainEvent = serializer.Serialize(domainEvent);
            deserializedEvent = serializer.Deserialize<T>(serializedDomainEvent);
            if (deserializedEvent is null)
            {
                return;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ERROR] Serialization/Deserialization failed: {ex}");
            return;
        }

        foreach (var handler in aliveHandlers)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await handler.InvokeAsync(deserializedEvent);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[ERROR] Handler execution failed: {ex}");
                }
            });
        }
    }

    private class WeakAction
    {
        private readonly MethodInfo _method;
        private readonly WeakReference? _target;

        public WeakAction(Delegate action)
        {
            _method = action.Method;
            IsAsync = _method.ReturnType == typeof(Task);
            if (!_method.IsStatic)
            {
                _target = new WeakReference(action.Target!);
            }
        }

        private bool IsAsync { get; }

        public bool IsAlive => _target == null || _target.IsAlive;

        public async Task InvokeAsync(object? parameter)
        {
            if (_target is { IsAlive: false })
            {
                return;
            }

            var instance = _target?.Target;

            if (!_method.IsStatic && instance == null)
            {
                return;
            }

            var result = _method.Invoke(_method.IsStatic ? null : instance, [parameter]);

            if (IsAsync && result is Task task)
            {
                await Task.Yield();
                await task.ConfigureAwait(false);
            }
        }
    }
}