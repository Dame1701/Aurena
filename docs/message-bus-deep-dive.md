# The message bus, from the inside — a deep dive on the FIFO queue

This is the companion to [`docs/message-bus.md`](message-bus.md). That note tells you the **rules** for
using the bus safely; this one tells you **how it works** and, above all, **why the per-subscriber FIFO
queue exists** — what it prevents, what the alternatives were, and why the design we chose is the right
one for this app.

If you only read one sentence: *the FIFO queue is a lock and an ordering guarantee rolled into one, handed
to every stateful subscriber for free, without any subscriber having to write locking code or the bus
having to serialise the whole app.*

The three types that matter:

- `IMemoryMessageBus` — the contract (`Aurena.Core/MessageBus/IMemoryMessageBus.cs`).
- `MemoryMessageBus` — the implementation (`Aurena.Infrastructure/MessageBus/MemoryMessageBus.cs`),
  registered once as a singleton (`Aurena.Infrastructure/ServiceCollectionExtensions.cs:23`).
- `SerialDispatcher` — the per-subscriber FIFO queue, a private nested class inside `MemoryMessageBus`
  (`Aurena.Infrastructure/MessageBus/MemoryMessageBus.cs:137`). This is the star of the show.

---

## 1. The shape of the bus in one pass

`Publish<T>` does not run any handler on the caller. It snapshots the subscriber list for the event type,
then hands each handler to *that subscriber's own queue*:

```csharp
// MemoryMessageBus.cs:40
public void Publish<T>(T domainEvent) where T : class
{
    if (!TrySnapshot(typeof(T), out var snapshot)) return;

    foreach (var handler in snapshot)
    {
        DispatcherFor(handler).Enqueue(() => handler.InvokeAsync(domainEvent));
    }
}
```

Three collaborators make that line work:

1. **`TrySnapshot`** (`MemoryMessageBus.cs:106`) copies the live handler list under a lock, so a handler
   subscribing or unsubscribing mid-publish can't corrupt the iteration. Publishing is a read of an
   immutable snapshot; mutation of the list happens elsewhere, briefly, under the same lock.

2. **`DispatcherFor`** (`MemoryMessageBus.cs:128`) resolves the queue *for the subscriber that owns this
   handler* — keyed on the subscriber **instance** via a `ConditionalWeakTable`
   (`MemoryMessageBus.cs:20`), with a single shared stand-in key for static handlers
   (`MemoryMessageBus.cs:27`). One subscriber instance ⇒ one queue, no matter how many event types it
   handles. This is the pivot that makes the whole design work — see §3.

3. **`SerialDispatcher.Enqueue`** (`MemoryMessageBus.cs:143`) appends the work to that subscriber's FIFO
   queue and, if the queue's pump isn't already running, starts one.

Handlers themselves are compiled once at subscription time into a
`Func<object?, object?, Task>` delegate (`Handler.Compile`, `MemoryMessageBus.cs:246`) — no reflection on
the hot path, and sync vs async handlers are unified behind a `Task`-returning shape (a sync handler's
delegate runs the body then returns `Task.CompletedTask`).

---

## 2. The FIFO queue itself

`SerialDispatcher` is deliberately tiny — a queue, a gate, and a boolean:

```csharp
// MemoryMessageBus.cs:137
private sealed class SerialDispatcher(CancellationToken shutdown, ILogger logger)
{
    private readonly Lock _gate = new();
    private readonly Queue<Func<Task>> _queue = new();
    private bool _draining;

    public void Enqueue(Func<Task> work)
    {
        lock (_gate)
        {
            _queue.Enqueue(work);
            if (_draining) return;   // a pump is already running; it will pick this up
            _draining = true;
        }
        _ = Task.Run(DrainAsync, shutdown);   // no pump was running; start exactly one
    }

    private async Task DrainAsync()
    {
        while (TryTakeNext(out var work))
        {
            try { await work(); }             // <-- the load-bearing await
            catch (Exception ex) { logger.LogError(ex, "Message bus handler execution failed"); }
        }
    }
}
```

Four properties fall straight out of this code, and each one is a design decision:

- **FIFO order.** `Queue<T>` is first-in-first-out, and `Publish` enqueues in call order, so a subscriber
  observes events in the exact order they were published. Verified by
  `Publish_DeliversEventsToASubscriberInPublishOrder` (`Aurena.Tests/MessageBus/MemoryMessageBusTests.cs:86`).

- **One at a time (serial).** The `while` loop takes the next item only after `await work()` for the
  previous item has **completed** — DB commit and all. A subscriber's handlers therefore never overlap,
  even across *different* event types, because they share one queue. Verified by
  `Publish_HandlersOnTheSameSubscriber_DoNotOverlap` (`MemoryMessageBusTests.cs:133`), whose comment notes
  this is "the guarantee that replaces `AudioPlayService._trackChangeLock`."

- **No re-entrancy.** Because the pump is draining one item and won't start the next until the current
  `Task` finishes, a handler that (indirectly) causes another event for the same subscriber sees that
  event *queued behind it*, not run inside it. No handler ever calls back into itself mid-flight.

- **Independent subscribers run concurrently.** Each subscriber has its *own* `SerialDispatcher` and its
  own pump. A handler blocked for a minute on subscriber A does not delay subscriber B at all. Verified by
  `Publish_SlowSubscriber_DoesNotBlockOtherSubscribers` (`MemoryMessageBusTests.cs:107`).

### The on-demand pump — why there are no parked threads

The pump is not a long-lived loop parked on a `BlockingCollection`. It is started by the *first* enqueue
that finds the queue idle, drains to empty, and exits (`DrainAsync` returns when `TryTakeNext` reports the
queue empty). The next enqueue starts a fresh one. So:

- an idle subscriber costs **zero** threads — nothing is parked waiting;
- a burst of N publishes costs **one** `Task.Run`, not N, because later enqueues see `_draining == true`
  and just append.

The correctness hinge is that `_draining` is flipped back to `false` under the **same lock** that checks
emptiness (`TryTakeNext`, `MemoryMessageBus.cs:178`). That closes the classic lost-wakeup window: a
concurrent `Enqueue` either sees a still-running pump (and appends) or sees `_draining == false` and starts
a new one. Work is never stranded, and two pumps are never running for one subscriber.

---

## 3. Why per-subscriber, and why FIFO — the actual "why"

Aurena's subscribers are **stateful services doing read-modify-write**. That single fact drives the whole
design.

### The problem it prevents

Take `PlaylistMediaLibrary` (`Plugins/Core/Playlists.Plugin`). It handles `AddPlaylistEvent`,
`SavePlaylistEvent`, `RemovePlaylistEvent`, `TracksRemovedEvent`, … and several of those **load a playlist,
mutate it, and save it back**. Run two of them concurrently for the same playlist and you get the textbook
**lost update**: handler B reads the row before handler A's write commits, then B's save clobbers A's
change.

`AudioPlayService` is the sharper case. It owns a *trio* of coupled fields — the playing track, its index,
and the collection. A skip that reads the current index while an in-flight track-change is half-way through
writing it gets a **torn read**: the wrong track plays on next / at track-end. This actually happened; an
earlier version mutated that state directly off the caller's thread and produced exactly that intermittent
bug (documented in `docs/message-bus.md`, "Worked example").

### The insight

Both bugs are the same bug: **two things touching one subscriber's state at once.** You can fix that with a
lock. But a lock is something each subscriber has to *remember* to take, on the *right* object, in the
*right* scope — and it still doesn't give you **ordering**. The bus already sits between publisher and
handler, and it already knows which subscriber a handler belongs to. So it can serialise *for* the
subscriber, and throw ordering in for free, by giving each subscriber a FIFO queue.

That is why `PlaylistMediaLibrary` has **no lock in it** and its handlers are plain `async Task` methods:
the serial queue *is* the lock. Each handler completes — commit included — before the next one for that
subscriber begins. The class documents this at its handler block; the invariant is called out in the
`IMemoryMessageBus` XML doc (`Aurena.Core/MessageBus/IMemoryMessageBus.cs:11`) as "an **architectural
invariant**, not an incidental detail."

### Why the queue is *per subscriber*, not one global queue

If the bus had a single global FIFO, every handler in the app would serialise against every other — a slow
playlist save would stall audio, indexing, the remote API, everything. That throws away all the app's
natural parallelism to solve a problem that is only ever *within* one subscriber's state. Per-subscriber
queues give the minimum serialization that fixes the bug (one subscriber's handlers) and the maximum
concurrency that's still safe (all subscribers run in parallel). The two tests at
`MemoryMessageBusTests.cs:107` and `:133` pin exactly this pair of properties.

### The limit — the queue guards the lane, not objects that leave it

The serial queue protects a subscriber's state **only while that state stays on the lane**. The guarantee
is about *handlers*, and it does not travel with an object. The moment a live, mutable aggregate escapes the
lane — cached as a dictionary value, handed out from a getter, or carried as an event payload — anything can
read or mutate it off the lane, and the queue offers no protection at all. `PlaylistMediaLibrary` learned
this the hard way: it cached the live `Playlist` entity, and `RefreshAsync` (UI thread) called `SyncTracks`
(`Clear` + `AddRange`) on that same cached instance while the remote search provider enumerated its tracks
on a Kestrel thread — a torn read / "collection was modified" throw the lane could not prevent, because both
sides were *off* it.

The fix is not another lock; it is to **stop the mutable entity from leaving the lane**. The cache holds an
immutable `PlaylistSnapshot`, frozen on the lane at the write site; readers get the frozen value; edits come
back as immutable value payloads (`PlaylistWrite`) that a handler hydrates into a throwaway entity *on* the
lane. This is the same boundary the play path already draws with `TrackCollectionSnapshot` (see
`docs/message-bus.md`, and the play-boundary snapshot). Rule of thumb: **if a type crosses a bus seam or is
shared out of a subscriber, it must be immutable** — the serial queue is a guarantee about who runs, not
about who can touch your objects.

---

## 4. What this buys the rest of the codebase

- **Handlers are single-threaded code.** Inside a handler you may read and write your subscriber's fields
  with no `Interlocked`, no `lock`, no `volatile` — the queue guarantees no other handler on that
  subscriber runs concurrently. This is the single biggest simplification the bus provides.

- **No lock objects, no lock ordering, no deadlocks.** There is no per-subscriber mutex to acquire in a
  consistent order, so the whole category of lock-ordering deadlocks can't occur.

- **Ordering is a guarantee, not a hope.** Past-tense notifications (`…Added`, `…Changed`) arrive in the
  order they happened. A `Stop` published after a `TrackChanged` is *seen* after it.

- **Publishers are cheap and non-blocking.** `Publish` returns as soon as it has enqueued; a high-frequency
  producer (audio callback) is never blocked by a slow consumer. For the callers that can't even afford the
  `Task.Run` hop, `PublishSync` (`MemoryMessageBus.cs:62`) runs *sync* handlers inline — at the documented
  cost of no ordering vs `Publish` (§6).

- **Deterministic tests.** Because "a subscriber is serial" is the contract, tests can swap in `SyncBus`
  (`Aurena.Testing/SyncBus.cs`) — a synchronous, inline, re-entrant implementation of the same interface —
  and get deterministic event chains without threads. The production async queue and the test sync bus are
  interchangeable precisely because the *observable* contract (one-at-a-time, in order) is the same.

---

## 5. The alternatives, and why we didn't pick them

| Alternative | What it is | Why it loses here |
|---|---|---|
| **Direct synchronous dispatch** (classic C# `event`, or MediatR-style in-process) | `Publish` loops the handlers and calls them on the caller's thread | Runs handlers **re-entrantly** on the publisher's thread; ordering depends on which thread published; every stateful subscriber must add its **own lock**; a slow handler **blocks the publisher**. This is the design we replaced — `AudioPlayService._trackChangeLock` was the lock it forced on us. |
| **One global FIFO for the whole bus** | A single queue drains all handlers for all subscribers | Correct but **serialises the entire app**: one slow playlist save stalls audio, indexing, the UI feed. Throws away all inter-subscriber parallelism to fix an intra-subscriber problem. |
| **Explicit per-subscriber locks** | Each subscriber takes its own `lock` in each handler | Works, but the discipline is **manual and easy to forget** (nothing enforces "same lock, every handler"), it **blocks a thread** for the whole handler (including async I/O — `await` under `lock` isn't even legal, so you'd block a pool thread), and it gives you **no ordering**. |
| **Fire each handler on the thread pool** (`Task.Run` per handler per publish) | Unbounded parallel dispatch | No serialization and no ordering at all — reintroduces every race the queue prevents, plus swallowed exceptions and thread-pool starvation under load. |
| **An actor framework** (Akka.NET) | Mailboxes = per-actor serial queues | This is essentially *what we built*, but as a large dependency with its own supervision/addressing/config model. We need one property (per-subscriber serial mailbox) and ~60 lines gives it. Not worth the conceptual and binary weight for an in-process desktop app. |
| **TPL Dataflow / `System.Threading.Channels`** | Bounded/unbounded producer-consumer primitives | Closer in spirit, and a `Channel` per subscriber with `MaxDegreeOfParallelism = 1` would work. But we'd still write the keying, the snapshotting, the compiled-delegate dispatch, and the on-demand pump around it. The bespoke `SerialDispatcher` is smaller than the glue would be, and owns its exact semantics with no surprises. |
| **A real message broker** (in-memory queue lib, or an out-of-process broker) | Durable/networked messaging | Massive overkill for **in-process** pub/sub between a host and its plugins in one address space. No serialization, network, or persistence needed — the events never leave the process. |

### Why ours is the superior choice *for this app*

The design is the smallest thing that delivers **exactly two guarantees** — *serial per subscriber* and
*ordered per subscriber* — while preserving **inter-subscriber concurrency**, with:

- **zero dependencies** (it's `Queue<T>`, `Lock`, `Task.Run`, `ConditionalWeakTable`);
- **no idle cost** (on-demand pump, no parked threads — §2);
- **no leaks** (weak keying on the subscriber; the strong reference lives in the handler list and is
  released on `Dispose`, so the queue entry is collected with the subscriber — see the *Lifetime* section
  of `docs/message-bus.md` and the GC test at `MemoryMessageBusTests.cs:195`);
- **enforcement** so the guarantee can't be quietly broken (§7).

It is not a general-purpose messaging system, and that's the point: it does one job — feed each stateful
subscriber a serial, ordered stream of events — and does it in a page of code you can hold in your head.

---

## 6. The limits of the guarantee (read this before you rely on it)

The FIFO queue only serialises **work that stays on the lane**. Three ways to fall off it:

1. **A handler that offloads its work.** If a handler wraps its body in `Task.Run(...)` or kicks off
   `_ = SomethingAsync()` and returns, its `Task` completes *before the work does* — the pump releases the
   next event while the previous work is still running. The serialization is gone. Mutation handlers must
   stay awaitable and run inline (`docs/message-bus.md`, rule 2).

2. **A caller that mutates lane-owned state directly.** The queue guards state a subscriber mutates *inside
   its handlers*. A public method that writes the same fields on the **caller's** thread runs off the lane
   and can interleave with an in-flight handler. Entry points must **publish an event and let a handler
   apply the change** — `AudioPlayService.SkipNextTrack()` publishes `SkipRequestedEvent` rather than
   touching the trio directly (`docs/message-bus.md`, "The rule for callers").

3. **`PublishSync`.** It runs *sync* handlers inline on the caller (`MemoryMessageBus.cs:62`), bypassing the
   queues, so it has **no ordering relative to `Publish`**. Use it only for subscribers that share no state
   with `Publish` handlers. Its async handlers are *not* run sync-over-async — they still go to the queue
   (test at `MemoryMessageBusTests.cs:176`).

Other honest trade-offs: the queue is **unbounded** (no backpressure — fine here because publish rates are
bounded by real events, not a firehose), and handler exceptions are **caught and logged, not propagated**
(`DrainAsync`'s `catch`, `MemoryMessageBus.cs:167`) — a publisher never learns its subscriber threw, which
is the right call for decoupled pub/sub but means handlers must handle their own failures.

---

## 7. How the guarantee is protected

Two Roslyn analyzers in `Aurena.CodeGeneration` make the invariant enforceable rather than merely
documented:

- **`AURBUS001` — `BusSerializationGuardAnalyzer`** flags the syntactic escape hatches (`_ = XxxAsync()`,
  `Task.Run(...)`, bare unawaited `Task`, `async void`) inside any class that subscribes to the bus — i.e.
  a *handler* letting its work escape the lane (limit 1 above).

- **`AURBUS002` — `BusLaneOwnershipAnalyzer`** flags a `public` method writing lane-owned state that a
  handler also writes — i.e. a *caller* mutating state off the lane (limit 2 above).

Both are build **errors**. The `message-bus-serialization-guard` skill walks the judgement call the
analyzer can't make (does the offloaded work actually share state?). Full detail on both lives in
`docs/message-bus.md` under Enforcement.

---

## See also

- [`docs/message-bus.md`](message-bus.md) — the rules for handlers and callers, enforcement detail, and
  lifetime/GC semantics.
- [`docs/ui-threading.md`](ui-threading.md) — delivery has no UI-thread affinity, so ViewModel handlers
  must marshal UI writes (`ViewModelBase.OnUi` / `RunOnUi` / `SubscribeOnUi`).
- `Aurena.Tests/MessageBus/MemoryMessageBusTests.cs` — the executable specification of every property
  described here.
