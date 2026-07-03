---
name: message-bus-serialization-guard
description: Apply when writing or reviewing Aurena code that subscribes to IMemoryMessageBus, or that uses fire-and-forget async (`_ = XxxAsync()`), `Task.Run`, or `async void` inside a class that also subscribes to the bus. Catches work that silently escapes the bus's per-subscriber serial-queue guard and reintroduces a race the class relies on the bus to prevent.
user-invocable: false
---

# Message-Bus Serialization Guard

`IMemoryMessageBus` gives each **subscriber instance** its own serial FIFO queue: that subscriber
observes events one at a time, in publish order, and never re-enters its own handlers. That ordering
is an **architectural invariant, not an optimization** — it is the concurrency guard that lets a
stateful subscriber run a read-modify-write (read a field, mutate it, publish) **without its own
lock**, because the bus guarantees the next event waits until the current handler's `Task` completes.

The trap: the guard only covers work that runs **inline inside an awaited handler**. Any code path
that mutates the same instance state but does **not** run on that serial queue silently defeats the
guard and reintroduces the exact race the class was trusting the bus to prevent. The bus's own XML doc
warns about this — but the warning is easy to miss precisely when you're adding one of the escape
hatches below.

---

## Terminology (use these words precisely)

- **Dispatch** — what `Publish<T>` does: the caller returns immediately, but the work is enqueued on
  the subscriber's serial lane and the bus **awaits** each handler's `Task`. Deferred, tracked,
  ordered. Refer to the `Publish` path as *dispatch*, never as "fire-and-forget."
- **Fire-and-forget** — a raw `_ = SomethingAsync()` / `Task.Run(...)` that **drops** the `Task`.
  Untracked, off-lane, exceptions swallowed. Reserve the phrase for this case only.

When you catch a violation, name it as *"fire-and-forget work that should be a dispatch"* — i.e. the
fix is almost always to `Publish` an event so the work rides the lane. (See `docs/message-bus.md`
"Terminology: dispatch vs fire-and-forget".)

## The bug pattern

A class both (a) subscribes to the bus and mutates instance state in its handlers, **and** (b) has a
non-handler entry point — a `public` method or property setter, typically called from the UI thread —
that touches the same state or kicks off the same async work fire-and-forget:

```csharp
internal class AudioPlayService
{
    private volatile ITrack? _pendingNextTrack;

    // Handler — runs on THIS subscriber's serial queue. Safe: serialized against other handlers.
    private async Task MediaTrackChanged(MediaEngineTrackChangedEvent e)
    {
        ...
        await PreloadNextAsync();          // sets _pendingNextTrack, prerolls the engine
    }

    // NON-handler entry point — runs on the CALLER's thread (UI), NOT the serial queue.
    public TrackPlayMode TrackPlayMode
    {
        get;
        set
        {
            field = value;
            _ = PreloadNextAsync();        // ⚠️ fire-and-forget: escapes the guard
        }
    }
}
```

`PreloadNextAsync` does *read next → set `_pendingNextTrack` → await → hand the engine a prerolled
provider*, non-atomically. The handler path and the setter path can now run **concurrently** (bus
thread vs UI thread) and interleave, leaving `_pendingNextTrack` disagreeing with what the engine
actually prerolled. The class's own comments ("the bus serialises every handler on this instance, so
these can no longer overlap") are **true for the handlers and false for the setter** — that mismatch
is the smell.

This is a real defect in this codebase (the `TrackPlayMode` fire-and-forget arrived with the
repeat/shuffle play-mode fix, which added the *second* concurrent preload path and turned a
single-caller pattern into a race).

---

## The three escape hatches to watch for

Inside — or reachable from — a class that subscribes to the bus and mutates shared instance state:

1. **Fire-and-forget async:** `_ = SomethingAsync();` — the continuation runs off the queue.
2. **`Task.Run(...)` inside a handler** — offloads the work so the handler's `Task` completes
   *before* the work does; the bus then releases the next event while the offloaded work is still
   mutating state. (A mutation handler must stay awaitable and run its work **inline**.)
3. **A `public` method / property setter that mutates the same fields** the handlers mutate, called
   from any thread other than the bus. Direct calls never touch the serial queue.

`async void` is a fourth, rarer form of (1).

---

## Required checks

When writing or reviewing any of the three hatches above:

1. **Does this class subscribe to `IMemoryMessageBus`?** (`Subscribe` / `SubscribeAsync` in its ctor.)
   If not, this skill does not apply — a normal lock analysis does.

2. **Does the escaping code touch instance state that a bus handler also touches?** Trace the fields
   read/written. If they overlap with any `Subscribe`d handler's fields, the guard is being bypassed.

3. **If yes, it's a defect.** Two fixes, in preference order:
   - **Funnel it back onto the queue (preferred).** Have the non-handler entry point *publish* a
     small internal event the class already subscribes to, instead of calling the work directly.
     Then all mutation lands on the one serial queue and the "no lock needed" reasoning holds for
     *every* caller. In the example: `TrackPlayMode`/`UpdateNextTrack` publish a
     `PreloadNextRequestedEvent` that `AudioPlayService` handles.
   - **Add an explicit lock** around the shared state — only if it genuinely cannot go through the
     bus. Note this abandons the bus's lock-free benefit, so the lock must then cover *every* access,
     handlers included.

4. **Distrust "handlers can't overlap" comments** next to a fire-and-forget or public setter. The bus
   serializes *handlers*; it says nothing about direct calls. A comment asserting serialization that
   sits beside a non-handler mutation path is the tell.

---

## Enforcement (AURBUS001) and where this skill still carries the load

A Roslyn analyzer — `BusSerializationGuardAnalyzer` (**AURBUS001**, build **error**, in `Aurena.CodeGeneration`)
— now flags the syntactic escape hatches inside a class that subscribes to `IMemoryMessageBus`:
fire-and-forget async (`_ = XxxAsync()`, `_ = Task.Run(...)`, a bare unawaited `Task`-returning
statement) and `async void`. It is **scoped to services**: types deriving from `ViewModelBase` or an
Avalonia `StyledElement` are excluded, because their fire-and-forget is dispatcher-confined and is the
UI-threading analyzer's (AURUI001) concern instead.

The analyzer catches the *shape*; it can't judge **intent** — whether the escaping work actually touches
state a handler also touches (required check #2), which is what turns a shape into a defect. So:

- **On an AURBUS001 warning**, apply this skill to decide the fix: funnel through the bus (preferred),
  add a lock, or — only when the work provably shares no state with any handler (e.g. a genuinely
  independent one-time startup task) — justify and suppress with a comment.
- **The analyzer does not police ViewModels.** For a VM that subscribes and does fire-and-forget onto
  shared state, this skill is still the only check — apply it at write time.

`EventClassificationAssert` remains orthogonal: it polices which events exist, not whether a
subscriber's state is only ever mutated on its serial queue.
