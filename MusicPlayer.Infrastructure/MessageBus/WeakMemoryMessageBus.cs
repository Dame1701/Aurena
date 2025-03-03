// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reflection;
using MusicPlayer.Core.MessageBus;

namespace MusicPlayer.Infrastructure.MessageBus;

public class WeakMemoryMessageBus : IMemoryMessageBus
{
    private readonly Dictionary<Type, List<WeakAction>> _handlers = new();

    private readonly MusicPlayer.Core.MessageBus.Serializers.MessagePackSerializer _serializer = new();
    //private readonly MusicPlayer.Core.MessageBus.Serializers.JsonSerializer _serializer = new();
    
    public void Subscribe<T>(Action<T> handler)
    {
        var eventType = typeof(T);
        if (!_handlers.TryGetValue(eventType, out var eventHandlers))
        {
            eventHandlers = [];
            _handlers[eventType] = eventHandlers;
        }

        eventHandlers.Add(new WeakAction(handler));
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
            weakAction.Invoke(_serializer.Deserialize<T>(serialisedDomainEvent));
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