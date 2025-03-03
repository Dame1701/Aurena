// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MusicPlayer.Core.MessageBus;

namespace MusicPlayer.Infrastructure.MessageBus;

public class MemoryMessageBus : IMemoryMessageBus
{
    private readonly Dictionary<Type, List<Action<object>>> _handlers = new();

    //private readonly Serializers.MessagePackSerializer _serializer = new();
    private readonly MusicPlayer.Core.MessageBus.Serializers.JsonSerializer _serializer = new();
    
    public void Subscribe<T>(Action<T> handler)
    {
        if (!_handlers.TryGetValue(typeof(T), out var eventHandlers))
        {
            eventHandlers = [];
            _handlers[typeof(T)] = eventHandlers;
        }

        eventHandlers.Add(obj => handler((T)obj));
    }
    
    public void Publish<T>(T domainEvent) where T : class
    {
        if (!_handlers.TryGetValue(typeof(T), out var eventHandlers))
        {
            return;
        }
        
        var serialisedDomainEvent = _serializer.Serialize(domainEvent);
        foreach (var weakAction in eventHandlers)
        {
            weakAction.Invoke(_serializer.Deserialize<T>(serialisedDomainEvent));
        }
    }
}