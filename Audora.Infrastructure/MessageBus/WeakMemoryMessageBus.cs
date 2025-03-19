using System.Collections.Concurrent;
using System.Reflection;
using Audora.Core.MessageBus;
using Audora.Core.Serializers;

namespace Audora.Infrastructure.MessageBus;

public class WeakMemoryMessageBus(IMessageSerializer<byte[]> serializer) : IMemoryMessageBus
{
    private readonly ConcurrentDictionary<Type, List<WeakAction>> _handlers = new();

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

        eventHandlers.RemoveAll(handler => !handler.IsAlive);
        if (eventHandlers.Count == 0)
        {
            return;
        }

        var serializedDomainEvent = serializer.Serialize(domainEvent);
        var deserializedEvent = serializer.Deserialize<T>(serializedDomainEvent);

        foreach (var handler in eventHandlers)
        {
            if (handler.IsAsync)
            {
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await handler.InvokeAsync(deserializedEvent);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Error invoking async handler: {ex}");
                    }
                });
            }
            else
            {
                try
                {
                    handler.Invoke(deserializedEvent);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error invoking sync handler: {ex}");
                }
            }
        }
    }
    
    private class WeakAction
    {
        private readonly WeakReference _target;
        private readonly MethodInfo _method;
        public bool IsAsync { get; }

        public WeakAction(Delegate action)
        {
            _target = new WeakReference(action.Target);
            _method = action.Method;
            IsAsync = _method.ReturnType == typeof(Task);
        }

        public void Invoke(object? parameter)
        {
            var target = _target.Target;
            if (target == null && !_method.IsStatic)
            {
                return;
            }

            _method.Invoke(target, [parameter]);
        }

        public async Task InvokeAsync(object? parameter)
        {
            var target = _target.Target;
            if (target == null && !_method.IsStatic)
            {
                return;
            }

            var result = _method.Invoke(target, [parameter]);

            if (IsAsync && result is Task task)
            {
                await task;
            }
        }

        public bool IsAlive => _target.IsAlive || _method.IsStatic;
    }
}