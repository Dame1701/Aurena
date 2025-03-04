// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace MusicPlayer.Core.MessageBus;

public interface IMemoryMessageBus
{ 
    void Subscribe<T>(Action<T?> handler);

    void Publish<T>(T domainEvent) where T : class;
}