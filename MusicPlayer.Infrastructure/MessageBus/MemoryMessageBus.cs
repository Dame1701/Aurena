// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MusicPlayer.Core.MessageBus;

namespace MusicPlayer.Infrastructure.MessageBus;

public class MemoryMessageBus : IMemoryMessageBus
{
    private readonly Dictionary<Type, List<Action<object>>> _handlers = new();

    public void Subscribe<T>(Action<T> handler)
    {
        if (!_handlers.TryGetValue(typeof(T), out var eventHandlers))
        {
            eventHandlers = new List<Action<object>>();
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

        foreach (var handler in eventHandlers)
        {
            handler.Invoke(domainEvent);
        }
    }
}