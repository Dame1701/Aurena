# The in-process message bus

`IMemoryMessageBus` (implemented by `MemoryMessageBus` in `Aurena.Infrastructure`) is the
in-process publish/subscribe backbone that the host and plugins use to stay decoupled. Most of it is
unremarkable pub/sub; this note exists for the one property that is **load-bearing and only partly
enforceable by tooling**, so it is easy to break by accident. A Roslyn analyzer catches the common
syntactic slips (see [Enforcement](#enforcement-aurbus001)); the *intent* check it can't make is what
the rest of this note is for.

## The invariant: per-subscriber serial dispatch

Every subscriber **instance** gets its own serial FIFO queue. The bus:

- delivers events to that subscriber **one at a time**, in **publish order**;
- never starts the next event for a subscriber until the current handler's `Task` has completed;
- never re-enters a subscriber's own handlers;
- runs **independent** subscribers concurrently (a slow handler only delays its own queue).

This is deliberate. It means a stateful subscriber can run a **read-modify-write without its own
lock**, because the bus already guarantees its handlers never overlap.

## Terminology: *dispatch* vs *fire-and-forget*

Two things get loosely called "fire-and-forget"; they are opposites and must be named apart.

- **Dispatch** — what `Publish<T>` does. The **caller** returns immediately, but the work is *not*
  forgotten: it is enqueued on the subscriber's serial lane and the bus **awaits** each handler's
  `Task` before starting the next (the `await work()` in `MemoryMessageBus`'s drain loop). Deferred,
  tracked, ordered. This is the safe, intended path — the caller walks away, the bus does not.
- **Fire-and-forget** — a raw `_ = SomethingAsync()` (or a handler that wraps its work in
  `Task.Run(...)`) that drops the `Task`. **Nobody** holds it: it runs off the lane, can overlap a
  handler, and its exceptions are swallowed. Inside — or reachable from — a bus subscriber that mutates
  shared state, this defeats the serial-dispatch guarantee and reintroduces the race (see rule 2).

Reserve "fire-and-forget" for the dropped-`Task` case only. The `Publish` path is a **dispatch**.

## Why it matters — a worked example

`PlaylistMediaLibrary` (`Playlists.Plugin`) handles `AddPlaylistEvent`, `SavePlaylistEvent`,
`RemovePlaylistEvent`, `TracksRemovedEvent`, … Several of these load a playlist, mutate it, and save it
back. If two of them ran concurrently for the same playlist, the second read could miss the first
write (lost update).

There is no lock in that class. The bus's serial dispatch **is** the lock: each handler completes — DB
commit and all — before the next one for that subscriber begins. The class documents this at its
handler block ("the message bus runs them on this subscriber's serial FIFO queue … that ordering is the
concurrency guard"), and it is the reason those handlers are `async Task` and `await` their work.

## The rules for handlers

1. **A mutation handler must be awaitable** — register it with `SubscribeAsync<T>(Func<T, Task>)` and let
   its `Task` represent *all* of its work, including the DB commit.
2. **A mutation handler must not offload its work.** Wrapping the body in `Task.Run(...)`, or kicking off
   fire-and-forget work and returning early, makes the handler's `Task` complete before the work does.
   The bus then releases the next event while the previous one is still running — the serialization
   guarantee is gone and the race is back. Run the work inline.
3. **Background, genuinely independent work is fine** *only* if it shares no state with other handlers on
   the same subscriber (e.g. a one-time startup backfill kicked off with `Task.Run` that touches a
   different table). When in doubt, keep it inline.

## Enforcement (AURBUS001)

`BusSerializationGuardAnalyzer` (`AURBUS001`, build **error**, in `Aurena.CodeGeneration`) flags the syntactic
escape hatches — `_ = XxxAsync()`, `_ = Task.Run(...)`, a bare unawaited `Task`-returning statement, and
`async void` — **inside any class that subscribes to `IMemoryMessageBus`**. It is scoped to *services*:
ViewModels and Avalonia controls are excluded (their fire-and-forget is the UI-threading analyzer's
concern, AURUI001).

The analyzer sees the *shape*, not the *intent* — it cannot tell whether the offloaded work shares state
with a handler (rule 2) or is genuinely independent (rule 3). So an AURBUS001 warning is a prompt to make
that call, not an automatic bug. When the work provably shares no state (a one-time startup backfill on a
different table is the usual case), suppress it with a justifying comment; otherwise funnel it through the
bus or run it inline. The `message-bus-serialization-guard` skill walks the decision.

## `PublishSync` caveat

`PublishSync<T>` exists for high-frequency callers (e.g. audio callbacks) that cannot afford the
`Task.Run` scheduling hop. It runs **synchronous** handlers inline on the calling thread; **async**
handlers are still routed to their serial queue exactly like `Publish`.

Because the inline sync handlers bypass the queues, `PublishSync` offers **no ordering guarantee
relative to `Publish`**. Only use it for subscribers that share no state with `Publish` handlers.

## Lifetime

Handlers are held **strongly**, so lifetime is governed solely by the `IDisposable` that `Subscribe`
returns:

- **Singletons** (the vast majority of subscribers — services and plugin view-models registered
  `AddSingleton`) never dispose. They are rooted by the container and live for the whole session, so
  their subscription does too. Just discard the returned `IDisposable`.
- **Shorter-lived subscribers** must dispose, or they leak — the bus roots them until they do. View-models
  should subscribe under ReactiveUI's `WhenActivated` and `.DisposeWith(...)` the subscription.

The per-subscriber serial dispatcher is still keyed weakly (`ConditionalWeakTable`): because the handler
list holds the subscriber strongly until its subscription is disposed, the dispatcher entry is collected
together with the subscriber once nothing roots it — no manual cleanup needed.

## See also

Because delivery has no UI-thread affinity, a **ViewModel** handler runs off the UI thread and must
marshal its UI-bound writes — see `docs/ui-threading.md` and `ViewModelBase`
(`OnUi` / `RunOnUi` / `SubscribeOnUi`).
