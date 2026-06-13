// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.MessageBus;

public interface IMemoryMessageBus
{
    IDisposable Subscribe<T>(Action<T> handler);

    IDisposable SubscribeAsync<T>(Func<T, Task> handler);

    void Publish<T>(T domainEvent) where T : class;

    void PublishSync<T>(T domainEvent) where T : class;
}