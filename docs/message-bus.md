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

But the queue guards a subscriber's state **only while it stays on the lane**. A live mutable object that
escapes — cached as a value, returned from a getter, or carried on an event — is no longer protected, and
an off-lane reader can tear against an off-lane writer. That is why `PlaylistMediaLibrary` caches immutable
`PlaylistSnapshot`s (not the live `Playlist`) and edits travel as immutable `PlaylistWrite` payloads: what
crosses a seam must be immutable. See `message-bus-deep-dive.md` §3, "The limit".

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

## The rule for callers: state changes go through the lane

The rules above keep a **handler's own work** on the lane. This one keeps **everyone else** off the
state. The serial-dispatch guarantee only covers state a subscriber mutates *inside its handlers*. A
public method that mutates that same state on the **caller's** thread runs off the lane entirely — it can
interleave with an in-flight handler (write–write / lost update) or read the state half-updated (torn
read), and no amount of handler discipline prevents it.

> **A subscriber's shared state is owned by its lane. An entry point reached from another thread does not
> touch that state directly — it publishes an event and lets a handler do the work.**

The entry point becomes a thin, thread-agnostic publisher; the mutation then happens on the lane like
every other change, serialised against every handler that touches the same state. An entry point that is
*already* on the lane — one handler calling another's body — mutates directly, because there is nothing to
serialise against.

### Worked example

`AudioPlayService` owns `_playingTrack` / `_playingTrackIndex` / `PlayingTrackCollection` on its lane.
Its navigation and lifecycle entry points are called from many threads — the transport UI, the remote
API, the assistant, and plugin workflows (jukebox, album save) — so they publish rather than mutate:

- `SkipNextTrack()` / `SkipPreviousTrack()` publish `SkipRequestedEvent`; the handler computes the target
  index **on the lane** (so its read of the current position can't race an in-flight advance) and
  republishes a track change.
- `Stop()` publishes `StopRequestedEvent`; the handler clears the trio on the lane. `OnPlaybackEnded`,
  already a handler, calls the same clear-body directly.
- `UpdateNextTrack()` and the `TrackPlayMode` setter follow the same shape via `PreloadNextRequestedEvent`.

An earlier version read/wrote that state directly from `SkipNextTrack`/`Stop` on the caller's thread; the
result was an intermittent "wrong track on next / track-end", the classic torn-read/interleave signature.

### Enforcement (AURBUS002)

`BusLaneOwnershipAnalyzer` (`AURBUS002`, build **error**, in `Aurena.CodeGeneration`) enforces this. In a
class that subscribes to `IMemoryMessageBus`, it flags a write to a field / auto-property from a **public**
method when a **non-entry-point** method (a handler or a private helper) also writes that member — i.e. a
public entry point mutating lane-owned state. `AURBUS001` is the complement: it catches a *handler* letting
its work escape the lane; `AURBUS002` catches a *caller* mutating lane state without going through the lane;
`AURBUS003` catches a *handler registered in a shape the bus cannot await at all*.

It is deliberately conservative to stay false-positive-free: it sees only direct assignments (not
collection-mutating calls like `_queue.RemoveAt(...)`), ignores writes made inside a `lock` (a class that
locks explicitly, e.g. `JukeboxService`, opted out of relying on the lane), and flags only `public`
writers. Two things it does **not** catch — a public method that reaches a write through a private helper,
and an off-lane *read* of a multi-field pair (keep such reads to one volatile field, as `PlayingTrackIndex`
does). As a runtime backstop for those, `AudioPlayService.LogIndexTransition` records the **managed thread
id** on every change to the playing position — a state change reported on a thread other than the lane is
the symptom.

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

## Enforcement (AURBUS003)

The same analyzer carries a second rule, and this one **does** apply to ViewModels. `AURBUS003` (build
**error**) flags a handler registered with the *synchronous* `Subscribe<T>(Action<T>)` overload that
reaches async work nothing awaits — whether the discarded `Task` is written straight into the lambda or
sits a helper or two away, which is how it usually hides:

```csharp
// AURBUS003: the bus has no Task to wait on, so the next update is delivered mid-reload.
_messageBus.Subscribe<PodcastLibraryUpdatedEvent>(_ => ReloadSubscriptions());
private void ReloadSubscriptions() => _ = LoadSubscriptionsAsync();

// The fix — the bus awaits the reload, so two updates can't rebuild the list at once.
_messageBus.SubscribeAsync<PodcastLibraryUpdatedEvent>(_ => LoadSubscriptionsAsync());
```

AURBUS001's ViewModel exemption holds because AURUI001 polices which *thread* a ViewModel writes on. But
nothing polices whether two of its handlers *overlap*: two correctly marshalled reloads still interleave
on the same `ObservableCollection`, and the serial queue was what prevented it. So AURBUS003 covers every
subscriber, ViewModels included.

Unlike AURBUS001 this rule reads intent, not just shape: the synchronous overload returns `void`, so
there is no version of "start async work here" that the bus can await. The fix is always `SubscribeAsync`.

One exemption: an unawaited `RunOnUi` is a *thread hop*, not an escape. `ViewModelBase.RunOnUi` posts to
the dispatcher, which has its own ordered queue, so two handoffs still reach the UI thread in the order
they were made. Holding the bus lane open for one would couple it to UI-thread availability — a cost for
a high-frequency progress event, with no ordering gained.

## `PublishSync` caveat

`PublishSync<T>` exists for high-frequency callers (e.g. audio callbacks) that cannot afford the
`Task.Run` scheduling hop. It runs **synchronous** handlers inline on the calling thread; **async**
handlers are still routed to their serial queue exactly like `Publish`.

Because the inline sync handlers bypass the queues, `PublishSync` offers **no ordering guarantee
relative to `Publish`**. Only use it for subscribers that share no state with `Publish` handlers.

## `PublishLatest` — latest-wins publishing

The serial queue is unbounded and never drops anything, so a slow handler makes its subscriber's queue
back up — and once it clears, the pump drains the backlog at full speed. For a burst of rapid user
gestures that replays the whole backlog instead of landing on the newest one. Switching tracks quickly
while a resolve is slow is the audible case: every track skipped past is heard starting in turn.

`PublishLatest<T>` is the opt-in fix. While a delivery of `T` is still pending on a subscriber's queue,
a newer publish **replaces** it rather than queueing behind it, so a burst costs that subscriber one
handler run — of the newest value — instead of one per publish.

**Only for a state signal.** Use it when the payload fully describes the desired end state, so acting on
the newest and discarding the superseded ones reaches the same place: *open this collection*, *play this
track*, *reload this list*. Never for a per-item command — *enqueue*, *rescan*, *skip*. Each of those
must run, and a dropped one is lost work. This is why conflation is chosen at the publish site rather
than configured on the bus: which events may be dropped is a property of the event, not of the transport.

**What it does not change.** Conflation is per (subscriber, event type), so it never merges across event
types, and it is O(1) — the dispatcher keeps a slot per key and enqueues a token per publish, rather than
scanning the queue. Each publish keeps its place in the subscriber's FIFO relative to other event types;
what a superseded publish loses is its *own* run, not the lane's ordering. Note the collapse is forwards:
the newest value takes effect at the **earliest** queued position, not the latest.

**Keyed conflation.** If the event carries a routing value the subscriber filters on — a library id, a
collection id — pass it as the `conflationKey`:

```csharp
// Without the key, a request addressed to the retro library would supersede (and so silently drop)
// one the albums library was about to act on.
bus.PublishLatest(new MediaLibraryRequestItemsEvent(Id), Id);
```

`IMemoryMessageBus`'s default implementation forwards to `Publish`, so a bus without queues (the
synchronous test bus) needs no conflation of its own — delivering every event is always correct, just not
coalesced. That also means **conflation is not observable through `SyncBus`**; tests that pin it run
against the real `MemoryMessageBus` (see `MemoryMessageBusConflationTests`).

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

## Tracing an operation (OpenTelemetry)

The bus can emit an **OpenTelemetry trace** per publish so you can watch a whole operation — from a
`Publish` through every subscriber it fans out to, including any downstream events a handler
publishes in turn — as a **waterfall**, with each subscriber's success/failure and timing.

- Each `Publish` opens a **producer span** named after the event type.
- Each subscriber invocation is a **consumer span** (named after the subscriber type), parented to
  that publish span — so all subscribers of one publish share a `TraceId` (correlation) and point
  back at the publish `SpanId` (causation).
- **`PublishSync` is deliberately *not* traced.** It is the high-frequency path (audio spectrum / VU
  levels via `GStreamerSpectrumProcessor`, scan-progress ticks) that fires many times a second; a
  span per call floods the viewer and evicts the interesting `Publish` traces, so it is excluded.
  If you ever need to trace a `PublishSync` event, publish it once through `Publish` instead.
- **High-frequency `Publish` events can be excluded by name** via `Tracing:ExcludedEvents` (a list of
  `typeof(T).Name` values). The default excludes `MediaEngineTrackPositionChangedEvent` — the engine's
  position tick, published several times a second to the transport, remote SSE and any plugin
  now-playing UI. An excluded event is still *delivered* normally; it just emits no producer or
  consumer spans. It's config, so you can start tracing one again by removing it — no rebuild.

  > A consumer span means the handler **ran without throwing**, not that it did meaningful work: a
  > subscriber that early-returns (e.g. the Podcast UI ignoring a position tick while an album plays)
  > still shows a successful span. The trace is truthful about *delivery*, silent about *significance*.
- A handler that publishes in turn nests its downstream publish span under its own consumer span,
  because that span is `Activity.Current` while the handler runs. This is real ambient propagation:
  it flows across the `Task.Run` dispatch hop (the bus captures the publish `ActivityContext` and
  re-parents the handler span to it) and into anything the handler calls next — e.g. EF Core's own
  spans nest under the handler automatically if you later add its instrumentation.
- A throwing handler's span is marked `Error` with the exception recorded. The generic error log in
  `SerialDispatcher` remains as the always-on backstop for when tracing is off.

All of this lives in `MemoryMessageBus` on a static `ActivitySource` (`MemoryMessageBus.ActivitySourceName`,
`"Aurena.MessageBus"`). **Subscriber signatures are unchanged** — there is no message envelope; the
correlation identity is the ambient `Activity`, reachable inside any handler as `Activity.Current?.TraceId`.

### Turning it on

Off by default, toggled like the other logs via config (`appsettings.json`):

```json
"Tracing": {
  "Enabled": false,
  "OtlpEndpoint": "http://localhost:18889",
  "ExcludedEvents": [ "MediaEngineTrackPositionChangedEvent" ]
}
```

When `Enabled` is false there is no listener, so `StartActivity` returns null and the instrumentation
costs nothing. When true, `ServiceCollectionExtensions.RegisterMessageBusTracing` attaches an OTLP
exporter pointed at `OtlpEndpoint`.

### Viewing it

Run a local OTLP receiver with a trace UI — the **.NET Aspire Dashboard** is the easiest:

```
docker run --rm -it -p 18888:18888 -p 18889:18889 mcr.microsoft.com/dotnet/aspire-dashboard
```

Open `http://localhost:18888` (note the login token it prints), set `Tracing:Enabled=true`, launch
Aurena, and the **Traces** view shows each operation's waterfall. Any OTLP-speaking viewer works as a
drop-in (otel-desktop-viewer, Jaeger all-in-one) — the endpoint is the only thing that changes.

> For a full walkthrough — where the shared `appsettings.json` lives per-OS, running the dashboard
> container, the login token, and launching Aurena with tracing on — see **`docs/tracing-setup.md`**.

The dashboard holds telemetry **in memory only**, with a bounded cap (~10k traces by default) and no
persistence — it evicts the oldest in bulk once full, and is wiped on container restart. That's fine
for a debugging session; raise the cap for a busy one with
`-e DASHBOARD__TELEMETRYLIMITS__MAXTRACECOUNT=50000` on the `docker run`.

## See also

Because delivery has no UI-thread affinity, a **ViewModel** handler runs off the UI thread and must
marshal its UI-bound writes — see `docs/ui-threading.md` and `ViewModelBase`
(`OnUi` / `RunOnUi` / `SubscribeOnUi`).
