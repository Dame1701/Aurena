// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.MessageBus;

/// <summary>
///     In-process publish/subscribe bus. Each subscriber instance gets its own serial FIFO queue: it
///     observes events one at a time, in publish order, and never re-enters its own handlers, while
///     independent subscribers run concurrently.
///     <para>
///         That per-subscriber serialization is an <b>architectural invariant</b>, not an incidental
///         detail. It is the concurrency guard that lets a stateful handler run a read-modify-write — load a
///         playlist, mutate it, save it — without its own lock, because the bus guarantees the subscriber's
///         next event waits until the current handler's <see cref="Task" /> completes. A handler that breaks
///         this by offloading its work onto <c>Task.Run</c> / fire-and-forget (so it returns before the work
///         is done) silently defeats the guard and reintroduces the race. Mutation handlers must stay
///         awaitable and run their work inline.
///     </para>
///     See <c>docs/message-bus.md</c> for the rationale and worked examples.
/// </summary>
public interface IMemoryMessageBus
{
    /// <summary>Registers a synchronous handler. See <see cref="IMemoryMessageBus" /> for the ordering contract.</summary>
    IDisposable Subscribe<T>(Action<T> handler);

    /// <summary>
    ///     As <see cref="Subscribe{T}(Action{T})" />, but names the subscriber explicitly for tracing. Use when
    ///     the handler is a capturing lambda: its compiler-generated closure type would otherwise be the trace
    ///     span name (e.g. <c>&lt;&gt;c__DisplayClass…</c>) instead of the owning type. The default forwards to
    ///     the un-named overload, so a non-tracing bus can ignore the hint.
    /// </summary>
    IDisposable Subscribe<T>(Action<T> handler, string subscriberName) => Subscribe(handler);

    /// <summary>
    ///     Registers an async handler. The bus awaits the returned <see cref="Task" /> before delivering the
    ///     subscriber's next event, so the handler must not offload its work (see <see cref="IMemoryMessageBus" />).
    /// </summary>
    IDisposable SubscribeAsync<T>(Func<T, Task> handler);

    /// <summary>As <see cref="Subscribe{T}(Action{T},string)" />, for an async handler.</summary>
    IDisposable SubscribeAsync<T>(Func<T, Task> handler, string subscriberName) => SubscribeAsync(handler);

    /// <summary>Publishes to every subscriber via its serial queue; returns without waiting for the handlers.</summary>
    void Publish<T>(T domainEvent) where T : class;

    /// <summary>
    ///     Publishes, running <i>synchronous</i> handlers inline on the caller (for high-frequency callers such
    ///     as audio callbacks); async handlers are still dispatched to their serial queue. Inline sync handlers
    ///     bypass the queues, so PublishSync gives no ordering guarantee relative to <see cref="Publish{T}" /> —
    ///     use it only for subscribers that share no state with <see cref="Publish{T}" /> handlers.
    /// </summary>
    void PublishSync<T>(T domainEvent) where T : class;
}