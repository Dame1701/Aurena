# Aurena — Code Review

> **Scope & method.** A focused, evidence-based review dated 2026-07-27 (branch `feature/AddGitHubMirroring`).
> A line-by-line pass over ~1,600 C# files is not a single sitting; this review deliberately concentrates on
> where the architecture concentrates *risk* — the concurrency-critical core (message bus, workflow
> scheduler/executor, resumable file copy, reconciliation, UI-thread marshalling) — plus codebase-wide pattern
> scans and a sample of everyday feature code. Every finding cites `file:line`. It complements, and reuses the
> vocabulary of, [`CODEBASE_KNOWLEDGE.md`](CODEBASE_KNOWLEDGE.md).
>
> **Files read in full / in depth:** `MemoryMessageBus`, `WorkflowScheduler`, `WorkflowExecutor`, `FileCopyNode`,
> `ReconciliationProcessor`, `ViewModelBase`, `WriteGatedCache`, `CrossfadeOrchestrator`, `SseConnectionManager`,
> `AlbumsPluginViewModel` / `TrackListViewModel` / `PodcastsPluginViewModel` / `PodcastDetailsViewModel` /
> `WorkflowsHubViewModel` (relevant regions), plus the `PlaylistMediaLibrary` / `PodcastMediaLibrary` handlers.
> **Scans (whole owned tree):** `async void`, blocking `.Result`/`.Wait()`/`GetAwaiter().GetResult()`,
> empty `catch {}`, `_ = …Async()` fire-and-forget, `Task.Run(`, and `Task.Run`-inside-bus-subscribers.
>
> **This is the second, deeper pass — the findings list below is now considered complete for the reviewed
> surface** (see the coverage map in §7 for what is and isn't covered).

---

## 1 · Overall assessment

**This is unusually high-quality code.** The concurrency-critical core is written with real care: intent is
documented at the point of subtlety, invariants are stated where they're relied on, and the hard cases
(cancellation, crash-recovery, idempotency, atomic publish) are handled deliberately rather than by accident.
The codebase-wide hygiene scans came back clean — **no `async void`, no empty `catch {}`** in owned code, and
blocking sync-over-async appears exactly once, deliberately and defensibly (`WriteGatedCache.Get`). The house
analyzers (event classification, immutability, bus-lane ownership, UI marshalling, typed IDs, UK spelling) are
build **errors**, which is why the core stays disciplined.

The defects that exist are **not** in the crown-jewel primitives — they're in everyday feature code that
*bypasses* those primitives (a plugin ViewModel firing `_ = Task.Run(...)` off its bus lane and mutating a
shared field from it). That's the honest headline: **the seams are excellent; the risk is code that steps
around them.**

> **Update (2026-07-27):** the one such bug in shipped code, **F1**, has since been resolved — the artwork
> sweep was moved into the workflow engine, so the Album tab no longer owns off-lane execution state. Details
> in §2 (F1) and the summary in §6.

Severity legend: 🔴 correctness/concurrency bug · 🟠 latent/edge-case defect · 🟡 clarity/refactor/perf · ✅ resolved.

---

## 2 · Findings

### ✅ F1 (RESOLVED) — Duplicate concurrent artwork scans + lost-cancellation race (`AlbumsPluginViewModel`)

> **Resolved 2026-07-27.** The artwork sweep was moved into the workflow engine as a new `ArtworkScanNode`
> (`Album.Plugin/Artwork/`). `AlbumsPluginViewModel` no longer owns execution: the `_ = Task.Run(...)`, the
> mutable `_artworkCts`, and `IsArtworkScanning` are gone. It now **submits** a workflow (exclusive key
> `"artwork-scan"`, which serialises sweeps so two can never overlap) on-lane via `SubscribeAsync`, and
> **observes** it read-only via `SubscribeOnUi<WorkflowStatusChangedEvent>` — so the only projection state is
> written solely on the UI lane (the inverse of the off-lane field this finding flagged). Cancellation goes
> through `engine.CancelAsync`. Guarded by `ArtworkScanNodeTests`. The original finding is retained below for
> the record.

**Where:** `Plugins/Feature/Album.Plugin/Albums/AlbumsPluginViewModel.cs:389-429` (`StartArtworkScan` /
`RunArtworkScanAsync` / `CancelArtworkScan`), launched from the bus handler `OnLibraryScanCompleted` (:379).

**What.** `StartArtworkScan` guards on `IsArtworkScanning` then fires `_ = Task.Run(RunArtworkScanAsync)`
(:396). But `RunArtworkScanAsync` only sets `IsArtworkScanning = true` **asynchronously via `RunOnUi`** (:407) —
so the flag isn't set synchronously when the guard is checked. Two `MediaLibraryScanCompletedEvent`s arriving
close together (both on the subscriber's lane, but the work escapes to the pool) can both observe
`IsArtworkScanning == false` and launch **two concurrent scans**. Worse, each scan does
`_artworkCts = new CancellationTokenSource()` (:406) and `_artworkCts = null` (:429) from a **pool thread**,
while `CancelArtworkScan` reads `_artworkCts?.Cancel()` (:401) from the **bus lane** — an unsynchronized
cross-thread field. The second scan overwrites the first's CTS, so:
- the first scan becomes **uncancellable**, and
- a cancel can **miss** entirely if it interleaves with the `= null` in the `finally`.

**Why it matters.** This is exactly the "shared state mutated off the owning lane" pattern the project's own
`AURBUS002` analyzer and the `message-bus-serialization-guard` skill exist to prevent — the `_ = Task.Run(...)`
is what escapes the lane and defeats the guard. Impact is moderate (duplicate network artwork fetching, a
cancel that silently no-ops), and the trigger (rapid successive scan-completions) is uncommon — hence 🔴 for
*category*, low probability in practice.

**Fix.** Set the guard **synchronously on the lane before launching**, and make the CTS ownership single-lane:
```csharp
private void StartArtworkScan()
{
    if (IsArtworkScanning) return;
    IsArtworkScanning = true;               // set on the lane, synchronously, before the Task.Run
    _artworkCts = new CancellationTokenSource();
    _ = Task.Run(() => RunArtworkScanAsync(_artworkCts.Token));
}
```
and have `RunArtworkScanAsync` take the token as a parameter (never re-read the field), and marshal only the
`IsArtworkScanning = false` reset. That keeps every `_artworkCts` write on the lane and removes the TOCTOU.

**Confirmed isolated (2nd pass).** The three other files the first scan flagged for `Task.Run` inside a
subscriber — `PlaylistMediaLibrary`, `PodcastMediaLibrary`, `PodcastsPluginViewModel` — were **regex false
positives** (the `.` in `Task.Run` matched the *space* in `async Task RunXxx` method signatures); none actually
uses `Task.Run`. The genuinely comparable code does it **right**: `PodcastsPluginViewModel.RunSearchAsync`
(`:202-247`) uses the `_searchCts?.Cancel()` → `var cts = new()`; `_searchCts = cts` → `if (_searchCts == cts)`
compare-before-reset pattern, and `TrackListViewModel.LoadTracksAsync` (`:364`) fetches off-thread but re-checks
`SelectedTrackCollection.CollectionId` inside `OnUi` and bails if superseded. Both are the exact guard F1 is
missing. **F1 is a one-off deviation, not a systemic idiom** — which makes it both lower-risk and a clean fix
(mirror the sibling code). The codebase even has dedicated bus events (`PreloadNextRequestedEvent`,
`AlbumIndexBackfillRequestedEvent`) whose comments explain they exist *specifically* to route work onto a serial
lane instead of `_ = Task.Run(...)`.

---

### 🟠 F2 — Async DB I/O runs on the single scheduler admission loop (`WorkflowScheduler`)

**Where:** `Aurena.Workflow/Scheduling/WorkflowScheduler.cs:141-173` (`OnCancelAsync`), awaited from the loop at
`:62`.

**What.** The scheduler's whole correctness rests on one serial loop owning all admission state (`:47-73`). For
a **queued** (not-yet-running) cancel, `OnCancelAsync` opens a DI scope and does an `await`ed DB round-trip
(`SingleOrDefaultAsync` + `SaveChangesAsync`, :159-165) **on the loop thread**. While that awaits, the loop
processes no other messages — a `Completed` from a finishing workflow is delayed, so its slot isn't freed and
the next admission is stalled for the duration of a database write.

**Why it matters.** It's correctness-safe (messages just queue), but it violates the loop's own design goal —
"workers run workflows *off* the loop and report back as a message" (:20-22). Under a slow DB (the SQLite file
is shared by every context) a cancel of a queued item introduces admission latency. Note the running-cancel
path (:143-146) correctly does *not* block — it just trips a token. Only the queued path regressed.

**Fix.** Keep the loop pure: remove the cancelled item from `_pending` on the loop, then hand the terminal-state
persistence to a worker task (as `RunWorkflowAsync` already does for execution) that reports back, or fold the
persistence into the executor path. Don't `await` DB work inside the message switch.

---

### 🟠 F3 — Between-file skip trusts length, not content (`FileCopyNode`)

**Where:** `Aurena.Workflow/Execution/FileCopyNode.cs:80` —
`if (destInfo.Exists && sourceInfo.Exists && destInfo.Length == sourceInfo.Length) { …; return; }`

**What.** The idempotent between-file skip treats a destination as "already copied" purely on **matching
length**. Within Aurena's own move/relocate paths that's sound (the comment's reasoning: the final file only
ever appears via a verified atomic publish). But the **export-to-arbitrary-destination** path (`ResumableCopyThreshold: 0`,
export to a user-chosen root) can encounter a *pre-existing, unrelated* file of the same name that happens to
share the source's byte length — and will **skip it, leaving the wrong content** at the destination. Note the
asymmetry: the *within-file* resume path verifies bytes (`VerifiedPrefixLength`, :170), but the *between-file*
skip does not.

**Why it matters.** Silent data-correctness gap on export; low probability (needs a same-name, same-length
collision) but the failure is invisible. 🟠 rather than 🔴 because Aurena-authored destinations don't hit it.

**Fix.** For the export path (or generally), gate the skip on more than length — e.g. compare mtime + length,
or fall through to the resumable copy whose `VerifiedPrefixLength` will detect the mismatch and re-copy. A cheap
improvement: when `ResumableCopyThreshold == 0`, don't take the length-only skip at all.

---

### 🟡 F4 — `PublishSync` inline handlers can overlap a subscriber's own `Publish` handlers (`MemoryMessageBus`)

**Where:** `Aurena.Infrastructure/MessageBus/MemoryMessageBus.cs:102-134` vs the per-subscriber serial lane
guarantee (:33-38).

**What.** The bus's headline invariant is "a subscriber never re-enters its own handlers." That holds for
`Publish` (everything goes through the subscriber's serial lane). But `PublishSync` runs **sync** handlers
*inline on the caller* (:127), bypassing the lane. If one subscriber instance has **both** a sync handler
(reached by `PublishSync`, e.g. an audio-thread tick) **and** an async handler (reached by `Publish`), the sync
handler can execute **concurrently with** that subscriber's async handler running on its lane — the two *do*
overlap. The XML comment acknowledges this ("keep them to subscribers that share no state with Publish"), so
it's a **documented caveat, not a hidden bug** — but it's an unenforced footgun: nothing stops a future
subscriber from mixing the two and quietly losing the lock-free-safety the bus otherwise guarantees.

**Fix (optional).** Either (a) add a debug-time assertion/analyzer that a subscriber instance doesn't register
both a sync `PublishSync`-reachable handler and a `Publish`-reachable async handler, or (b) at minimum elevate
the caveat from a code comment to `docs/message-bus.md`'s invariants list so it's discoverable.

---

### 🟡 F5 — Tracing keys and event-exclusion use unqualified `typeof(T).Name` (`MemoryMessageBus`)

**Where:** `MemoryMessageBus.cs:29, 75, 140-145` (and handler span naming). Exclusion set and span names use the
**simple** type name.

**What.** Two `AppEvent`s with the same simple name in different namespaces/assemblies collide — one entry in
`Tracing:ExcludedEvents` silences both; two spans render indistinguishably. Given the module-per-plugin layout,
same-simple-name events are plausible (`…ChangedEvent`).

**Fix.** Use `FullName` (or `Namespace.Name`) for the exclusion match and the span/tag; keep the short name only
for the human-facing display label if desired. 🟡 — observability-only, no runtime effect.

---

### 🟡 F6 — Duplicate-`Kind` reconciliation handlers would crash-loop the drain (`ReconciliationProcessor`)

**Where:** `Aurena.Infrastructure/Data/Reconciliation/ReconciliationProcessor.cs:66` —
`.ToDictionary(h => h.Kind)`.

**What.** If two plugins ever register an `IReconciliationHandler` with the same `Kind`, `ToDictionary` throws
`ArgumentException` **every pass**. It's caught by `RunAsync` (:166) and logged, so it doesn't crash the app —
but it silently disables *all* reconciliation and re-throws every 2 minutes forever.

**Fix.** Fail fast and loud at composition (validate uniqueness once at startup with a clear message), or
`GroupBy(h => h.Kind)` + log-and-pick-one, so one mis-registration doesn't wedge the whole processor. 🟡 —
needs a registration mistake to trigger.

### 🟠 F7 — Unserialised fire-and-forget listen-state saves can persist out of order (`PodcastDetailsViewModel`)

**Where:** `Plugins/Feature/Podcast.Plugin/Episodes/PodcastDetailsViewModel.cs:211, 276, 288` — three
`_ = SaveListenStateAsync(new ListenState { … })` sites, driven from `OnPositionChanged` (a bus handler) on
frequent position ticks, plus `TogglePlayed`. `SaveListenStateAsync` (body confirmed) opens its **own DI scope**
per call and commits independently — there is no gate serialising them.

**What.** The launches are ordered (all on the UI thread), but each returns a `Task` that runs concurrently to
completion. Two overlapping saves for the **same episode** race to commit; because completion order isn't the
launch order, an earlier-position write can land *after* a later one, persisting a **stale resume position**.
The `ShouldSave` throttle (:286) reduces how often two overlap but doesn't prevent it, and `TogglePlayed`'s save
can overlap a tick save too.

**Why it matters.** Symptom is a podcast occasionally resuming a few seconds earlier than where the user
actually stopped — annoying, not dangerous, and self-correcting on the next save. 🟠 (data-freshness, low
impact).

**Fix.** Serialise per-view: a single-slot gate (or a "latest wins" pattern — cancel/replace an in-flight save,
like `_searchCts`), or coalesce to one pending save. Simplest: `await` the previous save's task, or funnel
listen-state writes through a small serial queue keyed by episode.

### 🟡 F8 — Torn read of live playback state in the SSE snapshot (`SseConnectionManager`)

**Where:** `Plugins/Core/RemoteWeb.Plugin/Sse/SseConnectionManager.cs:78-82` — `SendSnapshotAsync` reads
`_audioService.PlayingTrackCollection` (:78) and then, separately, `_audioService.PlayingTrackIndex` (:82).

**What.** These are two independent reads of live playback state from an SSE-connection thread (off the audio
lane). If playback advances between them, the freshly-connected client is sent a collection paired with a
**mismatched index** (e.g. the previous track's collection with the new track's index).

**Why it matters.** Only affects the *initial* snapshot to a just-connected client, and the next broadcast
corrects it — so a brief wrong highlight. 🟡. Note the broadcast fan-out itself (`BroadcastAsync`, :41-50) and
the bounded drop-oldest per-connection channel (:56-61) are well designed.

**Fix.** Capture a single consistent (collection, index) pair — ideally from one atomic snapshot the audio
service already publishes (`MediaEngineTrackChangedEvent` carries both), rather than two live property reads.

### 🟡 F9 (verify) — Cancel during the crossfade start-up window (`CrossfadeOrchestrator`)

**Where:** `Aurena.Audio/CrossfadeOrchestrator.cs:98-142` (`Begin`) vs `144-164` (`Cancel`).

**What.** `Begin` sets `_active = true` and releases the lock (:112), then — *outside the lock* — calls
`next.Play()` (:115) and `FadeStarted?.Invoke(next)` (:118, which tells the routing engine `next` is now the
active engine), and only afterwards creates and assigns the ramp timer (:130-141). A `Cancel()` arriving in that
window sets `_active = false` and resets the mix to `SetFactors(1f, 0f)` (current audible, next silent), but does
**not** stop `next` or restore `_currentEngine` — while `FadeStarted` has already promoted `next` in the routing
engine. The result *may* be a transient inconsistency (the promoted `next` engine playing at a zero mix factor →
brief silence) until the next transport action re-establishes state.

**Why it matters — and why "verify".** The window is microscopic (between two adjacent statements) and the exact
audible effect depends on `IPcmBridge.SetFactors`/`PromoteFade` semantics and how `RoutingMediaPlayerEngine`
reacts to `FadeStarted`, which I did **not** trace end-to-end. The `_active`-flag mutual exclusion is otherwise
excellent (double-completes and double-cancels are correctly prevented; timers are disposed outside the lock).
Flagging as **verify, low severity** rather than asserting a definite defect.

**Fix (if confirmed).** Have `Cancel` restore coherent state when it interrupts a just-started fade (stop/settle
`next`, or make `FadeStarted` promotion conditional on the timer actually being armed), or narrow the window by
firing `FadeStarted`/`next.Play()` only after the timer is assigned under the lock.

---

## 3 · What's genuinely well done (worth preserving)

- **`MemoryMessageBus` serial dispatcher** (`:241-297`) — the on-demand pump (start one `Task.Run` on first
  enqueue, drain to empty, exit; idle flag flipped under the *same* lock as the emptiness check) is textbook
  correct and comment-justified. No parked tasks, no lost work, no per-publish task. The compiled-delegate
  handler (`Compile`, :375) avoids reflection in the hot path.
- **`WorkflowExecutor` cancellation discipline** (`:81-114, 162-190`) — the repeated, explained use of
  `CancellationToken.None` for terminal-state persistence (so a cancelled/faulted run can't be left `Running`
  and re-run by launch recovery) is a subtle correctness property handled consistently and documented at each
  site. This is the kind of thing that's usually a bug; here it's deliberate.
- **`FileCopyNode` resumable copy** (`:107-206`) — atomic publish via same-directory `.part` + `File.Move`,
  byte-verified resume (`VerifiedPrefixLength`) rather than trusting length, `ReadFully` guarding against short
  network reads. Genuinely robust across unreliable filesystems.
- **`WriteGatedCache`** (`:32-58`) — the one sync-over-async in the codebase is deliberate, offloads via
  `Task.Run` to dodge sync-context deadlock, double-checks under the gate, and `Debug.Assert`s the
  missing-initializer case while self-healing in Release. Correct double-checked locking with a `volatile`
  reader.
- **`ViewModelBase`** (`:96-100`) — `SubscribeOnUi` makes the correct thing (marshalled delivery) the easy,
  correct-by-construction thing.
- **`CrossfadeOrchestrator`** (`:98-225`) — a single `_active` flag as the source of truth under one `Lock`,
  timers disposed *outside* the lock (with the reasoning inlined), and a double-checked timer assignment
  (`:131-141`) that correctly handles a `Cancel` racing a `Begin`. Genuinely hard real-time code, handled well
  (modulo the F9 start-up window to verify).
- **`SseConnectionManager`** (`:52-74`) — per-connection **bounded, drop-oldest** channels so a slow web client
  sheds stale position frames instead of leaking memory; `ConcurrentDictionary` fan-out. The right primitives.
- **`TrackListViewModel.LoadTracksAsync`** (`:364`) and **`PodcastsPluginViewModel.RunSearchAsync`** (`:202`) —
  the two "load/search off-thread, apply on the UI thread only if still current" guards. These are the reference
  implementations F1 should copy.
- **Codebase-wide async hygiene** — the team clearly understands off-lane hazards: dedicated bus events exist
  purely to keep work on a serial lane (`PreloadNextRequestedEvent`, `AlbumIndexBackfillRequestedEvent`), each
  with a comment spelling out the race it avoids. That culture is why F1 stands out as an exception.

---

## 4 · Clarity / refactor / consistency suggestions (non-defect)

- **C1 — ViewModels reaching for `_messageBus.Subscribe` directly instead of the base helpers.**
  `AlbumsPluginViewModel:147-161` subscribes via the raw bus, so those subscriptions are **not** added to
  `ViewModelBase.Disposables` and don't get subscriber-name tracing. It's safe *because* this VM is a
  session-long singleton (never disposed), but it's inconsistent with the base class's whole reason to exist and
  invites a leak if copied into an owner-scoped VM. Prefer `Subscribe<T>` / `SubscribeOnUi<T>` from the base.
  (This is also the surface where F1's `Task.Run` lives — routing through the base won't fix F1, but it makes
  the "this handler runs on the lane" contract explicit.)
- **C2 — `VerifiedPrefixLength` byte compare** (`FileCopyNode:189-195`) could use
  `MemoryExtensions.CommonPrefixLength` / `Span.SequenceEqual` for both speed and clarity over the hand-rolled
  index loop. Correctness is fine; it's a readability/throughput nicety on the resume hot path.
- **C3 — `WorkflowScheduler.AdmitReadyWorkflows` sorts `_pending` on every message** (`:78`). Fine at expected
  N, but if the pending set ever grows, an insertion-ordered structure or a priority queue keyed on
  `CreatedAtUtc` avoids the repeated O(n log n). Micro; note only.
- **C4 — `FileCopyNode` burns the full retry budget on a permanently-missing source.** A missing `SourcePath`
  throws → `Failed` → retried with backoff up to the ceiling, all deterministically doomed. Consider classifying
  a missing-source as `Faulted` (terminal) rather than `Failed` (retryable) to fail fast.

---

## 5 · Recommendations (in priority order)

1. ~~**Fix F1**~~ — ✅ **Done (2026-07-27).** The artwork sweep now runs as a workflow (`ArtworkScanNode`); the
   Album tab observes it read-only and holds no execution state, so the off-lane pattern is gone.
2. **Fix F2** — keep the scheduler loop free of `await`ed I/O; it protects the engine's throughput guarantee.
3. **Decide on F3** — at least make the export path (`ResumableCopyThreshold == 0`) not take the length-only
   skip; it closes a silent data-correctness gap.
4. **Serialise the podcast listen-state saves (F7)** — the one other finding that can produce a user-visible
   wrong result (a resume position that regresses). Small, local fix (latest-wins CTS or a per-episode gate).
5. **Adopt F4/F5/F6/F8 opportunistically** — cheap hardening: namespace-qualified trace keys (F5), fail-fast on
   duplicate reconciliation kinds (F6), a documented note/guard on the `PublishSync` overlap caveat (F4), a
   single consistent (collection, index) read for the SSE snapshot (F8).
6. **Verify F9** — trace the crossfade cancel path through the PCM bridge, or add a targeted test that cancels a
   fade in its first tick, before deciding whether it needs a fix.
7. **Consider an analyzer for C1's pattern** — flag `_ = Task.Run(...)` / raw `_messageBus.Subscribe` inside a
   `ViewModelBase` subclass, the same way `AURBUS002` guards services. The core already proves the team's
   preferred enforcement mechanism is a build error, not a convention. This would have caught F1 at build time.

---

## 6 · Complete findings summary

| # | Sev | Area | One-line | Real-world likelihood |
|---|-----|------|----------|-----------------------|
| **F1** | ✅ **resolved** | `AlbumsPluginViewModel` | Off-lane `_ = Task.Run` + TOCTOU → duplicate/uncancellable artwork scans | Fixed 2026-07-27: sweep moved to workflow engine (`ArtworkScanNode`, exclusive key); tab now observes read-only |
| **F2** | 🟠 | `WorkflowScheduler` | `await`ed DB I/O on the single admission loop (queued-cancel path) | Low, but degrades under slow DB |
| **F3** | 🟠 | `FileCopyNode` | Between-file skip trusts length not content → silent wrong-content on export | Low (same-name+same-length collision) |
| **F4** | 🟡 | `MemoryMessageBus` | `PublishSync` inline handler can overlap a subscriber's own `Publish` handler | Documented caveat; unenforced |
| **F5** | 🟡 | `MemoryMessageBus` | Unqualified `typeof(T).Name` for trace/exclusion keys → name collisions | Observability only |
| **F6** | 🟡 | `ReconciliationProcessor` | Duplicate-`Kind` handlers crash-loop the drain silently | Needs a registration bug |
| **F7** | 🟠 | `PodcastDetailsViewModel` | Unserialised concurrent listen-state saves persist out of order | Low; brief resume-position regressions |
| **F8** | 🟡 | `SseConnectionManager` | Torn read of collection+index in the initial SSE snapshot | Low; initial snapshot only, self-corrects |
| **F9** | 🟡 | `CrossfadeOrchestrator` | Cancel in the fade start-up window may leave inconsistent engine/mix state | **Verify**; microscopic window |

**Open questions resolved this pass:**
- *"Is F1 a repeated idiom?"* → **No, isolated.** The other flagged files were regex false positives; the
  comparable code guards correctly (see F1's "Confirmed isolated" note).
- *"Concurrent album-load race in `TrackListViewModel`?"* → **Defended** by the `CollectionId` re-check inside
  `OnUi`.

**Still open (need author/domain knowledge, not code):**
- ~~**F1:** is `MediaLibraryScanCompletedEvent` ever raised twice in close succession?~~ Moot — **resolved**:
  the exclusive-key workflow serialises sweeps regardless of how often the trigger fires, and a redundant
  submission is a fast no-op (the node skips albums that already have art).
- **F3:** does any export consumer ever target a directory that may already hold unrelated same-named files? If
  exports always write a fresh/owned tree, F3 stays theoretical.
- **F9:** the audible effect depends on `IPcmBridge.SetFactors`/`PromoteFade` + `RoutingMediaPlayerEngine`'s
  reaction to `FadeStarted` — needs an end-to-end trace (or a targeted test) to confirm or dismiss.

---

## 7 · Review coverage map (what this review did and did not examine)

| Area | Depth | Notes |
|---|---|---|
| Message bus (`MemoryMessageBus`) | **Full** | Read line-by-line |
| Workflow engine (`Scheduler`/`Executor`/`FileCopyNode`) | **Full** | Read line-by-line |
| Reconciliation (`ReconciliationProcessor`) | **Full** | `ReconciliationQueue` not read |
| Audio real-time (`CrossfadeOrchestrator`) | **Full** | `RoutingMediaPlayerEngine`, `GStreamerPcmBridge`, navigators **not** read (relevant to F9) |
| Remote/SSE (`SseConnectionManager`) | **Full** | `SseEndpoint`/`SseEventRelay`/handlers not read |
| UI threading (`ViewModelBase`, sampled VMs) | **Good** | ~6 VMs sampled; most VMs/XAML unread |
| Data/EF (`WriteGatedCache`, `UnitOfWork` conventions) | **Sampled** | Repositories, contexts, migrations, entity configs unread |
| Pattern scans (`async void`, blocking, empty catch, fire-and-forget, `Task.Run`) | **Whole tree** | Clean except the items above |
| **Not reviewed at all** | — | Angular web client (`Aurena.Web/ClientApp`), Subsonic endpoints, Assistant/MCP tools, RetroFormats emulation stacks, SmartPlaylist engine, skins/theming, startup orchestration internals, CD-rip/encoding internals, all `.axaml` |

**Bottom line:** the reviewed surface — deliberately the highest-risk concurrency core plus representative feature
code — is in very good shape. Nine findings, **one** of which is a genuine (if low-probability, isolated)
concurrency bug in shipped code (F1); the rest are edge-cases, hardening, or observability. A reviewer wanting
*full* assurance should next take the audio routing/bridge path (to close F9), the SmartPlaylist query engine
(user-facing query building — injection/perf), and the Angular client (entirely unreviewed here).
