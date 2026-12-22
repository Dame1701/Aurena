// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MessageBus;

namespace Aurena.Testing;

// A synchronous IMemoryMessageBus for tests: dispatches inline + re-entrant on the test thread,
// so event chains are deterministic (the production MemoryMessageBus is async per-subscriber).
// Records every published event in Published. Reuse for any message-bus-driven service test.
public sealed class SyncBus : IMemoryMessageBus
{
    private readonly Dictionary<Type, List<Delegate>> _handlers = new();
    public List<object> Published { get; } = [];

    public IDisposable Subscribe<T>(Action<T> handler)
        => Register(typeof(T), handler);

    public IDisposable SubscribeAsync<T>(Func<T, Task> handler)
        => Register(typeof(T), handler);

    public void Publish<T>(T domainEvent) where T : class
    {
        Dispatch(domainEvent);
    }

    public void PublishSync<T>(T domainEvent) where T : class
    {
        Dispatch(domainEvent);
    }

    /// <summary>
    ///     The handlers registered for <typeparamref name="T" />, so a test can assert <i>how</i> a subscriber
    ///     registered. A <see cref="Func{T,TResult}" /> returning a <see cref="Task" /> is awaited by the real
    ///     bus and so runs under its per-subscriber serial guard; an <see cref="Action{T}" /> that starts the
    ///     work and returns escapes that guard. See <c>docs/message-bus.md</c>.
    /// </summary>
    public IReadOnlyList<Delegate> HandlersFor<T>()
        => _handlers.TryGetValue(typeof(T), out var list) ? [.. list] : [];

    private void Dispatch<T>(T domainEvent) where T : class
    {
        Published.Add(domainEvent);
        if (!_handlers.TryGetValue(typeof(T), out var list))
        {
            return;
        }

        foreach (var handler in list.ToArray())
        {
            switch (handler)
            {
                case Action<T> action:
                    action(domainEvent);
                    break;
                case Func<T, Task> asyncHandler:
                    asyncHandler(domainEvent).GetAwaiter().GetResult();
                    break;
            }
        }
    }

    private IDisposable Register(Type type, Delegate handler)
    {
        if (!_handlers.TryGetValue(type, out var list))
        {
            list = [];
            _handlers[type] = list;
        }

        list.Add(handler);
        return new Subscription(() => list.Remove(handler));
    }

    private sealed class Subscription(Action dispose) : IDisposable
    {
        public void Dispose()
        {
            dispose();
        }
    }
}