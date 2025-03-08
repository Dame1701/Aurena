// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.MessageBus;
using Audora.Core.MessageBus.Serializers;

namespace Audora.Infrastructure.MessageBus;

public class MemoryMessageBus : IMemoryMessageBus
{
    private readonly Dictionary<Type, List<Action<object>>> _handlers = new();
    private readonly JsonSerializer _serializer = new();
    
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
        
        foreach (var action in eventHandlers)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var message = _serializer.Deserialize<T>(serialisedDomainEvent);
                    if (message is not null)
                    {
                        action.Invoke(message);
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error invoking handler: {ex}");
                }
            });
        }
    }
}