// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;
using MessagePack.Resolvers;
using MusicPlayer.Core.MessageBus;
using MusicPlayer.Infrastructure.MessageBus.Resolvers;

namespace MusicPlayer.Infrastructure.MessageBus;

public class MemoryMessageBus : IMemoryMessageBus
{
    private static readonly MessagePackSerializerOptions Options = MessagePackSerializerOptions.Standard
        .WithResolver(CompositeResolver.Create(
            MusicFlippaResolver.Instance, 
            ContractlessStandardResolver.Instance
        ));
    
    private readonly Dictionary<Type, List<Action<object>>> _handlers = new();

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
        
        var serialisedDomainEvent = MessagePackSerializer.Serialize(domainEvent, Options);
        foreach (var weakAction in eventHandlers)
        {
            weakAction.Invoke(MessagePackSerializer.Deserialize<T>(serialisedDomainEvent, Options));
        }
    }
}