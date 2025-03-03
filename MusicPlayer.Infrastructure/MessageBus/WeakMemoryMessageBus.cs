// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reflection;
using MessagePack;
using MessagePack.Resolvers;
using MusicPlayer.Core.MessageBus;
using MusicPlayer.Infrastructure.MessageBus.Resolvers;

namespace MusicPlayer.Infrastructure.MessageBus;

public class WeakMemoryMessageBus : IMemoryMessageBus
{
    private static readonly MessagePackSerializerOptions Options = MessagePackSerializerOptions.Standard
        .WithResolver(CompositeResolver.Create(
            MusicFlippaResolver.Instance, 
            ContractlessStandardResolver.Instance
        ));
    
    private readonly Dictionary<Type, List<WeakAction>> _handlers = new();

    private class WeakAction(Delegate action)
    {
        private readonly WeakReference _target = new(action.Target);
        private readonly MethodInfo _method = action.Method;

        public void Invoke(object parameter)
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

        var serialisedDomainEvent = MessagePackSerializer.Serialize(domainEvent, Options);
        foreach (var weakAction in eventHandlers)
        {
            weakAction.Invoke(MessagePackSerializer.Deserialize<T>(serialisedDomainEvent, Options));
        }
    }
}