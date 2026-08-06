// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.MessageBus;

namespace Aurena.Workflow.Tests;

// A minimal in-test IMemoryMessageBus that just records what was published, so a test can assert the events a
// component emits. It never delivers to subscribers (nothing here needs that), so Subscribe is a no-op.
internal sealed class CapturingBus : IMemoryMessageBus
{
    public List<object> Published { get; } = [];

    public IEnumerable<T> PublishedOf<T>() => Published.OfType<T>();

    public IDisposable Subscribe<T>(Action<T> handler) => Noop.Instance;

    public IDisposable SubscribeAsync<T>(Func<T, Task> handler) => Noop.Instance;

    public void Publish<T>(T domainEvent) where T : class => Published.Add(domainEvent);

    public void PublishSync<T>(T domainEvent) where T : class => Published.Add(domainEvent);

    private sealed class Noop : IDisposable
    {
        public static readonly Noop Instance = new();

        public void Dispose()
        {
        }
    }
}
