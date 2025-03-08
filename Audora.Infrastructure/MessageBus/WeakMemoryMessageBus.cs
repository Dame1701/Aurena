// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using System.Reflection;
using Audora.Core.MessageBus;
using Audora.Core.MessageBus.Serializers;

namespace Audora.Infrastructure.MessageBus;

public class WeakMemoryMessageBus : IMemoryMessageBus
{
    private readonly ConcurrentDictionary<Type, List<WeakAction>> _handlers = new();
    private readonly MessagePackSerializer _serializer = new();

    public void Subscribe<T>(Action<T> handler)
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
        if (eventHandlers.Count <= 0)
        {
            return;
        }

        var serialisedDomainEvent = _serializer.Serialize(domainEvent);
        foreach (var weakAction in eventHandlers)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var deserializedEvent = _serializer.Deserialize<T>(serialisedDomainEvent);
                    weakAction.Invoke(deserializedEvent);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error invoking handler: {ex}");
                }
            });
        }
    }

    private class WeakAction(Delegate action)
    {
        private readonly WeakReference _target = new(action.Target);
        private readonly MethodInfo _method = action.Method;

        public void Invoke(object? parameter)
        {
            var target = _target.Target;
            if (target == null && !_method.IsStatic)
            {
                return;
            }

            _method.Invoke(target, [parameter]);
        }

        public bool IsAlive => _target.IsAlive || _method.IsStatic;
    }
}