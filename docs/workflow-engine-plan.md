# Workflow engine plan

> **Looking for how it works today?** [`workflow-engine.md`](workflow-engine.md) is the as-built reference
> (engine, nodes, the file-copy node, current consumers, the tab, and how to add a consumer). This file is the
> design rationale, the discarded alternatives, and the roadmap.

**Status:** PHASE 1 COMPLETE (branch `feature/MigrateToWorkflowEngine`) — the complete **dark engine** (`Aurena.Workflow.Abstractions` + `Aurena.Workflow` + `Aurena.Workflow.Tests`, commit `7d4f9524`, 2026-07-19) is merged and inert: wired into the host but unwired from any real consumer, so the queue stays empty and the migration creates empty tables. The deferred observability then landed (2026-07-19): the read-only **Workflows tab** (§12.5) and the debug **"enqueue a fake workflow"** action (§14). The engine now emits status by **publishing an immutable `WorkflowStatusChangedEvent` (`IIntegrationEvent`, in `Aurena.Core/Events/Integration/`) on the bus** at every transition + a throttled progress tick (replacing the earlier `IWorkflowProgressObserver` stub); the tab `SubscribeOnUi`s to it.

**PHASE 2a COMPLETE (2026-07-19)** — the first *real* consumer: the editor's **Write Tags** action is rerouted through the engine (§12.1). Prerequisite that made a plugin a consumer honouring §6: the submission surface (`IWorkflowEngine`, `WorkflowDefinition`, `WorkflowNodeDefinition`) moved into `Aurena.Workflow.Abstractions`, and node factories are contributed declaratively via a new `IWorkflowNodeRegistration` drained by the hosted service **before recovery**. `Album.Plugin` gained a `WriteTagsNode` (param = just `AlbumId`; re-derives tracks + on-disk sidecars; wraps the existing `ISidecarTagWriter`; safe-to-overlap; idempotent). `WriteTagsWorkflow` now confirms → keeps the optimistic `AlbumSaveConflictGate` → `SubmitAsync` (no inline write loop, no redundant DB re-commit); the modal `RunWriteTagsAsync` + `WriteTagsProgressDialog` are deleted (progress shows on the Workflows tab).

**PHASE 2b CORE COMPLETE (2026-07-19)** — album **relocation on rename** (§12.2) now runs through the engine. The synchronous Save is split: `AlbumSaveCoordinator` commits metadata + sidecars only (version-gated, no path change), then `AlbumSaveWorkflow` computes the target folder once and `SubmitAsync`es a `write-tags → file-copy → album-pointer-flip → album-cleanup` workflow, **exclusive on the album**. New in the engine: the domain-agnostic `FileCopyNode` (`"file-copy"`, verify-and-skip idempotent) + `IFileCollectionDescriptorProvider` (its `FileCopyNodeParameters` are public in the abstractions so a plugin can build a copy step). New in `Album.Plugin`: `AlbumRelocateDescriptorProvider` (maps the album's files → target), `AlbumPointerFlipNode` (the commit point — reuses the existing version-gated `SaveAlbumEditAsync`; conflict → retry), `AlbumCleanupNode` (reuses `QueueFolderDeletionAsync`). Deleted: `AlbumFolderSyncService.SyncFolderAsync` (folded into the copy node + descriptor) and the orphaned `AlbumEditOperations.ApplyMovedPaths`; the grid refreshes from the pointer-flip's `AlbumUpdatedEvent`. The pointer lags the disk, so playback keeps working through the move and a failed copy leaves the album in place. **Deferred:** the "pending relocation" busy-lock (§10) and rerouting Podcast's own copy calls. **Phase 3 (encoding) not started.**

**WORKFLOWS TAB OBSERVABILITY (2026-07-19/20)** — the read-only tab (§12.5) gained two things so fast real workflows are actually visible: a **"Recently completed" section** (terminal workflows move there, newest-first, capped at 30, timestamped, with a Clear action — because a real relocation finishes in ~ms and would otherwise vanish), and an **expandable per-node breakdown** on every row (chevron → the ordered steps with live status: pending / running / done / faulted, the running node showing its "File X of Y"). Both are pure projections of the existing `WorkflowStatusSnapshot` (`NodeNames` + `CurrentNodeIndex` + status) — **no engine changes**. Still read-only (no cancel/retry).

**RESUMABLE FILE COPY + BYTE-LEVEL PROGRESS (2026-07-20)** — groundwork for a network-copy consumer. `FileCopyNode` now, at or above `WorkflowEngineOptions.ResumableCopyThreshold` (default 64 MiB; set 0 to always stream, e.g. for network targets), streams each file into a temp `.part` in the same directory, **resuming from the last byte that still matches the source** (verified, not trusted — a torn tail is truncated and redone), with an fsync checkpoint every 8 MiB, cancellable every chunk, then an **atomic rename** to publish. It relies only on random-access write + intra-volume atomic rename, so it is correct on every real filesystem (not object-storage FUSE mounts). It reports **byte-level progress** while streaming (a "name · 45 MB / 120 MB" line + a byte-aware fraction), surfaced as a **live per-node bar** in the tab's expanded breakdown. Below the threshold it stays on the fast whole-file copy. The threshold is **per-copy** (`FileCopyNodeParameters.ResumableCopyThreshold`, overriding the engine default) so a local relocation keeps the fast path while a network copy forces streaming.

**COPY-ALBUM-TO-DESTINATION consumer (2026-07-20)** — the first code-configured *export* operation (§13, no UI): `Album.Plugin`'s `AlbumExportService.CopyAlbumToDestinationAsync(albumId, name, destinationRoot)` submits a single `file-copy` workflow (threshold 0 → always resumable) via a new `AlbumExportDescriptorProvider` (key `"album-export"`) that maps the album's files → `<destinationRoot>/<pool-relative path>` (mirroring the library structure); exclusive on album+destination; copy-only (source + DB untouched). It reuses everything already built — the caller just supplies a destination. This is the pattern the future encode-and-export operation composes with (`encode → file-copy`).

**ENCODE NODE (2026-07-20)** — first of the Phase-3 pieces: `AudioTransformation.Plugin`'s `encode` node + a shared `IAudioEncoder` seam (`GStreamerAudioEncoder`, decodebin → profile encoder → filesink) transcodes a set of files to an encoding profile. No consumer yet — it's the shared step the CD-rip producer workflow (`rip → db-store → encode`) and encode-and-export will compose. The GStreamer implementation combines the codebase's proven decodebin-pad-added + encoder-element patterns but needs a runtime smoke-test.

**COLLECTION EXPORT — DESIGNED, NOT BUILT (2026-07-21)** — the user-facing other half of Phase 3 (§12.6):
export an album / playlist / podcast to a chosen folder in a chosen encoding format, from a shared dialog on
each type's context menu. It composes what already exists — the `encode` node (transcode path), the
`file-copy` node (a "keep original format" path), and `TrackCollection` as the single surface all four
collection types already derive from — into a **one-node** workflow per export, with everything computed at
submit. Destination picking reuses Avalonia's folder picker plus a write-probe. **Retro is deferred** (its
formats are rendered by NostalgicPlayer, not decodable by GStreamer, so it needs a `retro-render` node first)
and podcasts export downloaded episodes only. See §12.6 for the decisions and the rejected alternatives.

**PHASE 3 COMPLETE + THE BOUNDARY REFACTOR (2026-07-21)** — the CD-rip producer chain
(`album-db-store → cd-rip → encode → write-tags → album-finalise`, exclusive on the drive) and **collection
export** both shipped and were verified end-to-end against a real disc and a real album. Retro export followed
(§12.7 R1–R4), which first required the **§17 Extensibility refactor**: `Aurena.Extensibility` now holds the
cross-plugin contribution contracts, export moved wholesale into `AudioTransformation.Plugin`, Album's node
parameters went back `internal`, `AlbumExportService` was deleted as callerless, and
`Aurena.Workflow.Abstractions` ended at **19 types naming no domain concept** — enforced from here on by
**AURWF001** rather than by prose. The Workflows tab also stopped being read-only: it draws each workflow as a
node diagram, keeps its history **in the database** (`MaxRecent` is a retention limit), and offers per-row
cancel / retry / delete.

**NODE DISCOVERY BY REFLECTION + THE ARTWORK NODE (2026-07-27, branch `feature/ArtworkscanInWorkflows`)** —
`IWorkflowNodeRegistration` and all nine registration classes are **deleted**. A node now declares its logical
name and display once in a `NodeIdentity` subclass beside it, derives from
`WorkflowNode<TIdentity, TParameters>`, and is discovered at boot by `WorkflowNodeDiscovery`; the type system
makes both mandatory, so a node cannot exist without a name and there is nothing to keep in sync. A central
`enum` of node names was considered and rejected (see `workflow-engine.md` → "Writing a node"). In the same
slice the **artwork sweep became a node** (§12.4), which fixed an off-lane cancellation race, and the demo
`DebugWorkflowNode` scaffolding was retired now that five real consumers exercise the surface.

**► ALL BUILT (designed 2026-07-27):**
1. **§19 crash-resume policy** ✅ (2026-07-31, commit `72d75ab0`) — a node marked non-resumable-across-restart
   (today: `cd-rip` alone) makes recovery mark the workflow `Faulted` instead of re-queueing it, so a rip no
   longer spins the drive up unbidden on next launch.
2. **§18 workflow origin** ✅ (2026-07-31, commit `72d75ab0`) — a persisted attribution string on the workflow,
   carried on the status snapshot, so a tab can re-attach to its **own** recovered workflow.
3. **§12.4 the library scan into the engine** ✅ (2026-08-04, verified working) — built as a **single**
   `scan-pool` node (whole selected-pool walk) `→ artwork-scan`, *not* the per-pool `scan-pool × N →
   scan-finalise` chain originally sketched, and per-key exclusive rather than the §9.2 global barrier. See the
   §12.4 progress note below and `docs/workflow-engine.md` "The library scan".

Design settled 2026-07-18/19 after reviewing the two ancestor engines (two earlier commercial render-farm engines, referred to below as Engine A and Engine B); every architectural fork is resolved. The design below is self-contained so a fresh session can implement the remaining phases.

**Goal:** A small, recoverable workflow engine that runs ordered, resource-affecting operations (tag-writing, folder moves, transcodes, deletes) as persisted jobs, so a multi-step procedure survives a crash and resumes cleanly. Its **first job (V1)** is to replace the album **save** system — today a bespoke, synchronous, non-recoverable sequence that writes tags (`Album.Plugin/Tracks/WriteTagsWorkflow.cs` + `AlbumSaveConflictGate`) *and*, on a rename, moves the folder (`AlbumFolderSyncService`) — with a durable, replayable workflow (§12.1–12.2). Tag-writing and relocation are **one system**: a rename does both. Later increments add **encoding** (CD-rip first). It **supersedes** the outbox idea floated for the cross-resource consistency gap in `docs/code-reviews/2026-07-17-architectural-review.md`: rather than a one-off outbox we build the engine, because the same machinery is needed repeatedly (tag-writing, relocation, transcode, and the future node-based workflow system, "V2").

---

## Non-goals (explicitly out of scope for V1)

- **No branching / DAGs.** A workflow is a strictly linear pipe of nodes. This is the intended design, not a V1 limitation — see §5.
- **No join/barrier primitive.** Falls out of "no branching" + "per-item work is serial inside a node" (§5). Nothing to synchronise.
- **No user-authored workflows, no visual editor.** V1 workflows are built **in code** by the initiating plugin. The node-based visual editor is V2.
- **No parallel/scheduled/triggered execution** beyond "many independent workflows run concurrently." Time-window scheduling (Engine A's `JobScheduler`) is V2.
- **No distributed/remote execution.** One process, one machine. All the WCF/remoting/agent machinery from the ancestors is dropped.
- **No library-hygiene UI in V1** (the "scan the pool for files with no DB row" audit). It is a separate future feature (§13).
- **No *interactive* workflow control in V1.** The V1 Workflows tab (§12.5) is **read-only** — count / active / stage / overall %. Cancel/retry buttons and per-file cancel are the V2 interactive job view.
- **No encode node in V1.** The engine is built to host one, but the encode node itself (wrapping Aurena's existing GStreamer transcode pipelines, CD-rip first) lands later (§12.3). V1's first consumer is the **album-save system** — the write-tags node **and** relocation together (§12.1–12.2), since an album rename does both.

---

## 1. Reference lineage — what we took and what we dropped

Both ancestors are large, old (Engine A is .NET Framework 4.8, ~2010) render-farm engines. We mined the **design**, not the code.

**Taken:**
- **The def/runtime-status split** (Engine B) — persist the immutable workflow plan separately from mutable per-node status. This is what makes recovery possible.
- **Reset-in-flight-on-restart** — an interrupted node is re-run, leaning on idempotent replay rather than mid-operation checkpointing.
- **Central, event-driven allocation** (Engine B; Engine A migrated pull→push) — we take the event-driven central-queue shape. We do **not** take its capability-masked worker pool (capability bitmask) — that is the price of safe *arbitrary* concurrency, unneeded for a single-user system (§8–§9).
- **Event-driven advancement** (Engine A's `AutoResetEvent` wake, `scanQueue` on job-state change; Engine B's `ScanQueue()` at ~10 event points) — no wall-clock polling in the core.
- **Logical-name node resolution** — resolve nodes via a registry keyed by a logical name, so refactors don't strand persisted workflows.

**Dropped:**
- All distribution: WCF/`MarshalByRefObject`, remote JobAgents, cross-agent version checks, the three execution backends (collapse to one in-process executor).
- Engine A's **floating licensing** / "frozen" processor state — capability config *is* the concurrency limit here.
- **Serialised .NET blobs** for the workflow definition (`GZipDecompress(blob) as WorkFlow`). Brittle across type/assembly changes, and it blows up on the *recovery* path — the worst place. We persist a **logical definition** and rehydrate through the registry instead (§11).
- The `…PendingFinish` status pair — a threading-handshake artefact of the polling design; our serial-lane model collapses it to the clean outcome vocab (§4).
- Timer-driven polling — the only timer in Engine B (`JobScheduler`) is the optional time-window feature, which is V2.

---

## 2. Core model and vocabulary

- **Workflow** — an ordered, linear sequence of nodes, built and persisted as a unit, then run. Each node runs only if the previous one succeeded. A workflow is either *safe-to-overlap* or *exclusive* (§9).
- **Node** — one operation (copy, encode, album-store). Implements `IWorkflowNode`. Its `Start` is **idempotent** and self-verifying (§7). Domain-agnostic nodes (file copy/move) live in the engine; domain-specific nodes live in plugins (§6).
- **Worker** — one of a small bounded pool of `N` execution slots that drain the queue (§8). `N` is the throughput/concurrency limit and doubles as the transcode throttle.
- **Outcome vocabulary** (a node/workflow terminal state):
  - `Succeeded`
  - `Failed` — retryable; the engine retries up to the ceiling.
  - `Faulted` — terminal / needs intervention (the bounded-retry ceiling, so a poisoned job doesn't re-run every launch forever). Surfaced to the user.
  - `Cancelled` — cooperative stop at a clean boundary.
  - `Aborted` — immediate drop; artefacts left for the node's own next-run cleanup.

---

## 3. Design principles

1. **Persist-then-run.** Build the workflow → commit it → run it. The persisted state is the source of truth. A crash before the commit is as if nothing happened; after it, recovery re-runs.
2. **Correctness comes only from idempotent `Start` replay.** Progress is ephemeral/advisory (lost on crash, rebuilt). The engine persists only the workflow definition, the current node index, and the attempt count — never a node's internal progress (§7, §11).
3. **Event-driven, never polling.** Node completion drives the next allocation. Launch recovery is a one-shot kick, not a poll.
4. **Immutable bus payloads.** Any event/command the engine or a node publishes obeys the existing immutability rules (deeply immutable, snapshots/writes, `ImmutableArray<T>`) — see CLAUDE.md and `docs/message-bus.md`.
5. **The engine is domain-agnostic.** It locks on opaque keys, resolves nodes by logical name, and never references a plugin or a domain type (§6).
6. **Smaller is the direction.** Phase 1 is purely additive (a new feature — see §14), but every Phase-2 wire-up *reroutes and deletes* an existing path.

---

## 4. (reserved — vocabulary is §2)

---

## 5. Workflow shape: linear, serial-within-node, barrierless

A workflow is a straight sequence — e.g. `copy → pointer-flip → cleanup`, or (future) `encode → copy`. The second node consumes the first's outputs. There is **no branching** and there is **no join/barrier**, and the two facts are linked:

- **Multi-item work is serial inside a node.** "Encode an album's tracks" does *not* fan out into parallel engine nodes; a single encode node iterates the album's files **one at a time** and completes when the last one is done. Because the per-item work is serial, "don't advance to `copy` until every file is encoded" is automatic — `copy` is simply the next node after the encode node completes. There are no parallel branches, so there is nothing to join. (Engine C precedent: one `copy` step wraps a whole camera-card of files internally; the engine only ever saw `copy`.)
- **Concurrency is across workflows, not within one.** Many independent workflows run at once (a background album relocate while the user renames a different album and kicks off its own workflow). Within a single workflow, nodes are sequential.
- **The GStreamer throttle is the worker-pool size, for free.** Because per-workflow encoding is serial, the only source of concurrent transcodes is concurrent workflows, already bounded by the `N`-slot pool (§8). No separate "max pipelines" knob is needed (a per-kind cap can be layered on later if one kind starves another).

Modelling the album's many files as *one* iterating node (rather than N nodes) keeps the workflow shape independent of file count and keeps recovery a single node index.

### 5.1 Multi-file collections inside a node

When a node is handed a multi-file collection (via `IFileCollectionDescriptor`), it **iterates internally** — the engine does **not** fan out one node per file. The "once every file is done, this stage is finished" behaviour is achieved by the node reporting `Succeeded` when its loop drains; the join is *implicit in node completion*, not an engine barrier (there are no parallel branches to join). Execution:

1. **Input** — the node resolves the file set + target layout from `IFileCollectionDescriptor` at execution time.
2. **Serial loop** — process the files one at a time, keeping *advisory* progress ("file 7 of 40") for the UI. That progress is **never persisted**; it is rebuilt on resume.
3. **Per-file skip** — before each file, check whether it is already done (destination present-and-verified for a copy; output present for an encode). Done → skip; partial/missing → (delete the partial and) do it. This is what makes `Start` idempotent.
4. **Completion** — when the loop drains, report `Succeeded`. That single report advances the workflow to the next node. No per-file engine bookkeeping.
5. **Failure** — a file that cannot be processed makes the node report `Failed`; the engine retries the **whole node**, but step 3 skips the already-done files and only redoes the failing one. Persistent failure → ceiling → `Faulted`.
6. **Crash mid-file** — recovery re-runs the in-flight node's `Start`, which re-derives the done-set and resumes at the incomplete file. Persisted state stays a **single node index**; the per-file position is re-derived, never stored.

This gives per-file resume and per-file progress *without* engine fan-out. A *read-only* whole-workflow view — count / active / stage / overall % — **is** V1 (§12.5). What stays V2 is *interactive* per-file granularity: a jobs UI listing each file and cancelling a single file. The node-internal model doesn't preclude it (expose per-file sub-progress via `GetProgress` later) but doesn't pay for it in V1.

---

## 6. Assembly topology

"As much as possible in a new library DLL in the core/kernel area" — a **new** assembly in the core layer alongside `Aurena.Core`/`Aurena.Infrastructure`, **not** inside `Aurena.Core` (that would make Core a god assembly). Names below are illustrative.

| Assembly | Layer | Contains | References |
|---|---|---|---|
| **`Aurena.Workflow.Abstractions`** | core, neutral | `IWorkflowNode`, `NodeIdentity`, `IFileCollectionDescriptor`, the outcome enum, the node-registry read contract, the **generic resource-key + claim** types | ~nothing |
| **`Aurena.Extensibility`** | core, neutral | cross-plugin **contribution contracts only** (§17.3) — no behaviour | Core, Abstractions |
| **`Aurena.Workflow`** (engine) | core | scheduler + bounded worker pool, admission (§9), persist-then-replay recovery + rollback, **reflection node discovery**, the workflow `DbContext` + migration, the hosted service, and the **generic file-copy/move node** | Abstractions, Core |
| **`AudioTransformation.Plugin`** | plugin | the encode node *(V2)* | Abstractions |
| **`Album.Plugin`** | plugin | the album-store node + `IFileCollectionDescriptor` impl + the pointer-flip command + its lane handler | Abstractions |
| **`RetroFormats.Plugin`** | plugin | the retro-collection-store node + descriptor impl | Abstractions |

**Rules:**

- **The abstractions are their own DLL — the one non-negotiable.** Plugins reference **only** the abstractions, never the engine. If `IWorkflowNode` lived in the engine, every workflow-participating plugin would compile against the engine internals (scheduler, locks) and couple to them, breaking clean-plugin-removal. A plugin depends on a tiny, stable contract, not the churny engine.
- **The generic file-copy/move node lives in the engine, not a plugin.** It is domain-agnostic (operates via `IFileCollectionDescriptor` + the filesystem). Only *domain-specific* nodes (encode, album-store, retro-store) live in plugins.
- **A node's parameter type lives with its node** — in `Aurena.Workflow.Abstractions` **iff** the node it
  configures lives in the engine (`file-copy`, `verify-sources`). A plugin's node keeps its parameters
  `internal`; a submitter in another assembly obtains the node through a contribution
  (`Aurena.Extensibility`), never by constructing its parameters. This is the positional form of the two rules
  below, added after they were broken four times without anyone noticing — see **§17**.
- **The engine references targets by an opaque key/id, never `AlbumId`.** An exclusive workflow (a relocation) names its target as an opaque key, not a domain type — otherwise album types leak into the engine. Each plugin maps its own typed id onto the key (Album maps `AlbumId` → key). The engine never knows what an album is.
- **A plugin's workflow slice is cohesive and self-contained.** The album-store node, its descriptor impl, the pointer-flip command, and the lane handler that applies it **all live in `Album.Plugin`**. The command is a *domain* event internal to the plugin (node publishes; the plugin's own lane handler applies it on the album lane), so no cross-assembly command contract leaks.
- **No cycles:** `Core ← Abstractions ← Engine`; `plugins → Abstractions (+ Core)`; `engine → Core`. The engine never references a plugin.

---

## 7. The node contract

```
IWorkflowNode:
    StartAsync(context, cancellationToken)     // begin/re-run this node's work; MUST be idempotent; returns the outcome
    RollbackAsync(context, cancellationToken)  // undo this node's partial artefacts when it can't resume on recovery (§11)
    GetProgress()                              // ephemeral/advisory only — rebuilt, never trusted for correctness
    // completion is the WorkflowOutcome returned by StartAsync (Succeeded/Failed/Faulted/Cancelled/Aborted)
```

- **Cancel and abort are not node methods — they are the engine tripping the token.** The engine holds a `CancellationTokenSource` per in-flight workflow and passes its token into `StartAsync`. *Cancel* = trip the token; the node observes it cooperatively at a clean boundary (for a multi-file node, between files in its serial loop — cancel granularity is **per-item, not mid-item**) and returns `Cancelled`. *Abort* = the engine stops awaiting the task and marks it `Aborted`; the abandoned partial is reclaimed by the node's own idempotent `Start` on its next run (or `Rollback`). A separate `Cancel()`/`Abort()` method would carry the *same* cooperative constraint (it could only set a flag the loop polls) while adding plumbing the token already provides — the token has to thread the node's `await`s regardless. A **queued** (not-yet-started) workflow needs no node at all: the engine drops it from the queue and marks it `Cancelled`.

- **`Start` is idempotent and self-verifying; the node owns its own resume semantics.** The engine never persists per-item progress. On re-run (retry or crash recovery), `Start` inspects the world and does the right thing:
  - **File-copy node:** re-verify the destination against the source. Files already present-and-verified are **skipped**; an incomplete/partial file is **deleted and re-copied**. Progress is *re-derived from the filesystem* — more robust than a persisted "files already copied" list, which can lie about a file that copied then corrupted.
  - **Encode node (V2):** discard any partial output and re-encode whole (all-or-nothing; a half-transcode is garbage).
  The engine just re-runs the in-flight node's `Start`; each node decides how much it can resume.
- **A node that *can't* resume on recovery reports `Failed`, and the engine calls its `Rollback`** to undo partial artefacts (§11). Most nodes are always-resumable, so this fires only for external-source producers (a CD-rip whose disc is gone). No separate "can-resume" query is needed — a `Start` that reports `Failed` on the recovery path drives the rollback.
- **Nodes may do filesystem/external IO directly**, but **domain-data mutations go through a command to the owning lane** (§10).
- **Nodes are resolved by logical name** from a registry. Persisted workflows store the logical name, never an assembly-qualified type. A removed plugin's node degrades to a graceful `Faulted` at recovery, not an `Assembly.Load` crash. *As built (2026-07-27), a node's name and display are declared once in a `NodeIdentity` subclass beside it and the engine **discovers nodes by reflection** — the per-plugin `IWorkflowNodeRegistration` this bullet originally described is deleted. See `workflow-engine.md` → "Writing a node".*
- **`IFileCollectionDescriptor`** (in the abstractions) is how a domain object presents its file set + target layout to the generic copy node: domain plugins (Album/Retro) implement it; the copy node consumes it. Direction stays domain-plugin → contract, never copy-node → Album.
- **A node's parameters are a typed template, not a property bag.** Each node kind owns an immutable `…Parameters : IWorkflowNodeParameters` record in its plugin (`WriteTagsNodeParameters(AlbumId AlbumId)`), and derives from `WorkflowNode<TIdentity, TParameters>` — the base pairs the node to *both* its identity (§7, above) and its template, and owns (de)serialisation. At submission the engine serialises the template to JSON opaquely (by runtime type); at run/recovery it hands the JSON back through `IParameterisedWorkflowNode.BindParameters`, and the base rehydrates the concrete type so the node body reads `Parameters` fully typed. The engine never references a concrete template — domain-agnostic intact. Templates carry only small serialisable values (ids, paths); rich inputs (the file list) are re-derived at run time, which is what keeps `Start` idempotent. (Typed ids round-trip via the `[PrefixedGuidId]` JSON converter.) *This is the Engine A node/parameter-object pattern.*

---

## 8. The scheduler: a bounded-concurrency queue

A persisted queue of workflows, drained by a **small bounded pool of workers** (N slots — the throughput knob, so several jobs run at once without swamping the machine). Allocation is **event-driven**: a worker frees up, or a workflow is submitted → the scheduler picks the next admissible workflow (§9) and runs it. No wall-clock polling.

- **Most workflows are "safe to overlap"** and simply run when a slot is free; a small, rare set is **exclusive** and gates the others (§9).
- **Bounded, not unlimited.** N caps how many run at once, which doubles as the transcode throttle — you don't want twenty encodes contending for the CPU. A per-kind cap (e.g. "≤2 encodes") can be layered on later if profiling shows one kind starving another; not needed for V1.
- **No capability-VP / lock / claim machinery.** An earlier design gave each worker a capability mask and used per-resource reader/writer locks — the price of making *arbitrary* concurrency safe. For a single-user system the far simpler admission model in §9 (a tiny exclusive set; everything else free) covers what the locks did. The capability/RW-lock model is recorded as a **future option** if throughput or precision ever demands general per-resource concurrency; the node/queue model does not preclude adding it back.

---

## 9. Admission: safe-to-overlap vs must-be-exclusive

The concurrency model is deliberately small. Rather than a general lock system, workflows fall into two classes.

**Safe to overlap (the default — run freely under bounded concurrency):** metadata-edit propagation (tag-writing), CD-rips, encodes. Concurrent access between these is at worst a self-healing torn read, and DB conflicts are caught by the **existing optimistic version-check** (`Album.Plugin/Tracks/AlbumSaveConflictGate` — compares the album's DB `Version` and prompts on conflict). These carry no exclusive claim; they just run.

**Must be exclusive (a small, rare set):** only operations that would create an *unrecoverable* hazard for a concurrent job:
- **Scan** — reconciles existing pool content against the DB; a concurrent *mutator* would make it read half-written state (§9.2).
- **Relocation** (V1, on a rename) — *moves* files, so a concurrent reader of the same album hits a *vanished* file. Can't be detected-and-resolved after the fact, only prevented.

**Why not a general reader/writer lock.** The precise per-resource RW lock we first designed (writer-preference, FIFO, `(resourceKey, mode)` claims) exists to make *arbitrary* concurrency safe. A single-user system rarely has conflicting jobs in flight, and the two genuinely-unsafe operations (scan, relocation) are rare and deliberate — so a tiny exclusive set plus the existing optimistic guard covers everything the lock did, with a fraction of the machinery. The full lock/claim model is a future option (never *wrong*, only more than needed).

### 9.1 Metadata edits are synchronous; only the file work queues

A metadata edit commits to the DB **synchronously on the album lane** — immediate, so the UI shows it at once. Only the *file consequence* (propagate tags into the files; later, move the folder) becomes a queued workflow. So editing is **never blocked** by the queue — the queue only ever sits between the DB and the disk, never between you and your edit. The optimistic version-check handles a sync edit racing a running workflow (e.g. a scan bumping the album's version mid-edit).

### 9.2 Scan admission (exclusive against mutators, concurrent with producers)

Scan is exclusive against **mutators of existing pool content** — relocation and tag-write (a torn read of half-written tags). On request with conflicting work in flight or queued, prompt the user:
- **Cancel the conflicting jobs and scan now** — cooperative `Cancel`, then scan.
- **Queue the scan** — it waits until the conflicting work drains.

**Drain, don't just wait:** once a scan is queued, no *new* conflicting workflow is admitted to start (else a steady trickle starves it) — running ones drain, the scan runs, normal service resumes. Draining is also *safer* than cancelling: it lets a pending tag-propagation finish before the scan reconciles from disk, otherwise the scan reads the old file tags and reverts an un-propagated edit.

Scan **can overlap pure *producers*** (CD-rip, import) — a producer writes into a *new, isolated* folder the scan handles cleanly (§9.3). So for V1, whose consumers (tag-write and relocation) are both *mutators*, scan is simply "exclusive; drain-or-cancel"; the producer-overlap becomes relevant when the rip node lands (Phase 3).

### 9.3 Producing workflows write an upfront placeholder entry

A workflow that *produces* a new album (CD-rip, import) must not let a concurrent scan create a duplicate DB entry. The scan resolves albums by **`(MediaPoolId, pool-relative DirectoryPath)`** — verified in `TrackScanService.ResolveAlbumAsync` (GetOrCreate on that key; comment: "a directory maps to exactly one album"). So the producer:
1. Creates the **folder + a placeholder DB entry first**, with the matching pool-relative `DirectoryPath` — the entry *is* a durable anti-duplicate claim, so a concurrent scan **updates** it rather than creating a second.
2. Writes files directly into the folder, and drops its rich metadata **sidecar** early (the scan reconciles metadata from the sidecar, so even a mid-rip scan gets correct names).
3. A transient partial album (a mid-rip scan reconciling to "4 of 12 tracks") is accepted and self-heals; an **end-of-rip rescan** reconciles to the final state.

No temp dir and no separate folder-claim (the DB entry *is* the claim). The crash case is handled by recovery rollback (§11). *(All Phase 3, with the rip node.)*

---

## 10. The engine ↔ bus contract

The engine and its nodes must land their effects in existing plugin data under Aurena's serial-lane rules (`AURBUS002` — state owned by a lane is mutated only on that lane; an off-lane entry point publishes an event). The workflow runner is "another thread" from a plugin's perspective, so:

- **Nodes do filesystem / external IO directly** (no lane owns the filesystem; the busy-lock guards it — see below).
- **Domain-data mutations go through a command to the owning lane.** The album-store node does not write `AlbumContext` directly; it **publishes a command** (e.g. `RelocateAlbum`) that the **Album plugin's** handler applies on the **Album lane**, and the node's success is the resulting notification. This keeps album data owned by the album plugin and makes the Album lane the true linearisation point; the workflow just *sequences* it.

**The album "busy" marker (for relocation) is a projection of the in-flight exclusive workflow on that album, not a persisted flag.** During a relocation (V1, on a rename) the album must not take a second structural edit; "busy" = "a relocation workflow is in flight for this album", derived from the live queue and rebuilt at launch (§11), never a stored `IsBusy` bool (which a crash would strand). Two enforcement layers where it applies: the UI disables the edit affordance, **and** command handlers reject a structural write to a busy album (the UI is not the only entry point — assistant, remote API). The marker is lane-owned: set/cleared via a published event, never from the UI thread. (V1's tag-write is *safe-to-overlap* — §9 — so it takes no busy-lock; the optimistic version-check handles a concurrent edit.)

---

## 11. Persistence and recovery

**Own `DbContext`, own SQLite tables** (the workflow engine is a wholly separate system; putting it in the kernel `AurenaContext`/Core would bloat Core). The two-table split mirrors Engine B's def/status separation:

- **Workflow-definition table** — one row per workflow: id, the **logical definition** (ordered logical node names + their parameters, *not* a serialised object graph), current node index, attempt count, overall state, submission order/timestamp.
- **Node-status rows** — per-node status for the workflow (the fine-grained form of "current node index + attempt count").

There is **no separate claims table** — the exclusive/busy state (§9, §10) is derived from the in-flight workflows themselves (a *scan* is exclusive; a *relocation* names its target album), reconstructed from the recovered queue.

**Launch recovery bootstrap** (engine-intrinsic; distinct from reconciliation, §13):
1. **Rehydrate** persisted workflows + node states from the tables, resolving nodes through the **logical-name registry** (not deserialising a blob — a renamed type degrades to a graceful `Faulted`, not a crash on the recovery path).
2. **Reconstruct the exclusive/busy state** from the recovered queue *before* anything runs — so the first allocation pass doesn't admit a workflow that conflicts with a recovered scan/relocation.
3. **Resume or roll back, per incomplete workflow** (incomplete = persisted-but-not-marked-complete = crashed mid-flight). Examine the in-flight node:
   - **Resumable → resume** — re-run its `Start`; it re-derives progress and continues (§7). Most workflows are always-resumable (copy/tag-write/relocation just re-verify).
   - **Not resumable → roll back and mark `Failed`** — undo the partial artefacts. The main case is an external-source producer (a CD-rip whose disc is gone): the rollback deletes the partial folder + the upfront placeholder entry (§9.3), and the user re-rips. So a crashed rip leaves nothing to tidy by hand. *(This "rollback" — undo partial artefacts on can't-resume — is distinct from the relocation `cleanup` node, which is a forward best-effort step; see §12.2.)*
4. **Kick once** — a single allocate/scan pass. Thereafter node-completion events self-sustain the cascade (no polling after the kick; same shape as Engine A `rebuild → ScanQueue`).

---

## 12. Worked example: album save

A "save" splits into a fast, synchronous **metadata commit** and one or more deferrable **file consequences** run as workflows. The edit (from the track/album sidecar) commits synchronously to the DB on the album lane — instant, dialog as today — because the DB is the source of truth and the metadata is location-independent. Then a workflow propagates that edit into the files. **Both file consequences are part of V1** because they are one user operation (album save), split only by what changed:
- **Name unchanged** (edit track titles, year, genre…) → **tag-write only** (§12.1).
- **Name changed** → **tag-write *and* relocate** (§12.2) — the folder is named after the album, so a rename creates a new folder, moves the (re-tagged) files in, and deletes the old one. The tag-writing system is *incomplete* without this: `AlbumFolderSyncService` does it today as part of save.

Encoding is later still (§12.3).

**Crash-safety wrinkle (applies to every file-consequence workflow):** the metadata commit and the workflow-enqueue must be **one durable sequence** (the album-lane handler commits metadata and persists the workflow together), so recovery finds *both or neither*. Otherwise a crash between them orphans the edit (DB updated, files never reconciled, nothing heals it).

### 12.1 V1: replace the tag-writing system

`Album.Plugin/Tracks/WriteTagsWorkflow.cs` is today a bespoke, synchronous, modal, **non-recoverable** sequence: confirm → a **point-in-time** conflict check (`AlbumSaveConflictGate`) → write each track's tags from its sidecar (`MediaScan/AlbumTagWriter.WriteTagsFromSidecarsAsync`, iterating the files with a progress dialog + cancellation) → commit the DB track details. V1 replaces it with a real workflow:

- The **metadata commits to the DB first** (durable), then a **write-tags node** propagates the sidecar edits into the track files.
- The node is the multi-file-collection case (§5.1): iterate the tracks, write tags to each (serial, verify-and-skip on resume), advisory progress via `GetProgress`, cooperative `Cancel`. It **wraps the existing per-file writer** (`AlbumTagWriter`); the engine replaces only the bespoke *orchestration*.
- It is **safe-to-overlap** (§9): tags are written in place, so concurrent access is at worst a self-healing torn read. It **keeps the optimistic `AlbumSaveConflictGate` version-check** (it does *not* take an exclusive lock); the engine gives it **recovery + visibility + retry**, not exclusivity. (Scan is exclusive *against* it, as a mutator — §9.2.)
- **This makes tag-writing crash-safe and retryable, which the synchronous version is not:** DB-committed-first + a recoverable file-propagation node means a crash mid-write resumes and finishes (DB and files end consistent), and a locked file retries instead of failing the whole edit.
- **Concrete reroute-and-delete** (net-shrink): delete the bespoke `WriteTagsWorkflow` orchestration; keep/reuse `AlbumTagWriter` *and* `AlbumSaveConflictGate` inside/around the node.

Lower-risk than relocation as the first consumer (tags written in place — no location-pointer authority, no folder moving) while still exercising every core mechanism: the multi-file node, admission, recovery, retry, progress/cancel.

### 12.2 Relocation — the other half of album save (when the name changes)

Part of V1, not a later phase: when the album name changes the on-disk folder must move to match. The rename builds a workflow that writes the new tags **and** relocates — `write-tags → copy → pointer-flip → cleanup` (a name-unchanged save omits the last three). The relocation portion:
- **copy** — critical; success = every file verified present at the new path.
- **pointer-flip** — the commit / linearisation point (right after copy; the `db-store`, done as a command on the album lane, §10). Now the album authoritatively lives at the new path.
- **cleanup** — best-effort; delete the old folder. An ordinary retryable/recoverable node.

**Consistency during the in-flight window:** DB name = new, location pointer = old, disk = old → the pointer matches the disk, so playback (which re-derives the path from the authoritative pointer) keeps working from the old location while the rename is already visible. The pointer flips only *after* copy succeeds, so a failed copy leaves the album fully working in its old location. UI state is **"pending relocation"** (the save already happened); the busy-lock prevents a *second conflicting structural edit*, it does not make the user wait to see their rename. This phase also folds in the existing `Podcast.Plugin/Files/FileCopyService.cs` and `Album.Plugin/Albums/AlbumFolderSyncService.cs`, rerouted through the engine's copy node.

### 12.3 Later: encoding (CD-rip first)

The first encode node wraps Aurena's existing GStreamer transcode pipelines, starting with the CD-rip path (`AudioTransformation.Plugin/CdRipper`). Lives in `AudioTransformation.Plugin`; per-track encoding is the same serial multi-file-node shape (§5.1).

A CD-rip is a **pure producer** — it creates a *new* album — so it follows §9.3: create the folder + upfront placeholder entry (keyed on `(MediaPoolId, pool-relative DirectoryPath)`), drop the CDDB sidecar early, write tracks in, end-rescan to finalise. Because it produces into a new isolated folder, it is **safe-to-overlap** and can run concurrently with a scan (§9.2). A crash mid-rip can't resume (disc gone) → recovery marks it terminal rather than re-queueing it. *(Two corrections, 2026-07-27 — see **§19**, which supersedes this sentence: the outcome is **`Faulted`**, not `Failed`, because `Failed` is retryable and would retry into the same wall; and the unwind covers **only the in-flight node**, not the placeholder entry, because per-row Retry — which did not exist when this was written — resumes at the faulted node and needs the completed nodes' work still in place. Also **not built**: recovery currently re-queues every in-flight workflow unconditionally.)*

### 12.4 Scanning + get-artwork in the engine (✅ BOTH HALVES BUILT — artwork 2026-07-27, scan 2026-08-04)

> **PROGRESS (2026-07-27): the get-artwork half is BUILT** — `artwork-scan` (`Album.Plugin/Artwork`) wraps the
> existing sweep as a node, exclusive on its own key; the Album tab submits it and only *observes* the status
> stream. It fixed a real race (the tab owned the sweep on `Task.Run` with an off-lane `_artworkCts` —
> `CODE_REVIEW.md` F1), and the Scan hub's separate "finalising" strip plus its two events were deleted with it.
>
> **PROGRESS (2026-08-04): the scan half is BUILT and verified working** — but with three deliberate divergences
> from the design below. (1) **One `scan-pool` node for the whole selected-pool walk**, not per-pool `scan-pool
> × N`: a single node kept `MediaScanCoordinator`'s single shared walk + end-of-run prune and the existing
> progress events unchanged; per-pool nodes would have fragmented the session/prune model. (2) **No
> `scan-finalise` node** — the coordinator already finalises at the end of its walk. (3) **Per-key exclusive on
> `"scan"`**, *not* the §9.2 global "engine empty" barrier + cancel-or-queue-then-drain dialog (that stays
> deferred). The node lives in `Aurena.UI` (`ScanPoolNode`, wrapping an extracted `IMediaScanCoordinator`);
> artwork is appended as a *contributed* follow-on via a new `IPostScanContributor` (`Aurena.Extensibility`), so
> the host never names artwork. The `MediaLibraryScanCompletedEvent → submit artwork` trigger is retired (the
> event stays for the smart-playlist indexer). As-built detail: `docs/workflow-engine.md` "The library scan".

Move media scanning and artwork-fetching into the engine too — **not** by splitting scanning into many nodes, but by running the existing scan code **as a node**. Shape: a **scan-media node per selected pool**, chained, then a **get-artwork node** at the end — `scan-pool-1 → … → scan-pool-N → get-artwork`. This is a **linear chain, not fan-out** (just a workflow with more than two nodes). The nodes **wrap the existing scan/artwork code** and emit the same progress events, so all existing UI hooks stay; the payoff is a **centralised job/cancel view** fed by the engine's queue+status — one place to watch and cancel everything. This is the strongest argument for the engine as the app's *unified job substrate*. Its *watch* half ships early as the read-only Workflows tab (§12.5); the *cancel-everything / per-scan-node* interactive half is what earns its keep once ≥2 consumers exist, and stays V2.

**Scan admission** is *exclusive against mutators, concurrent with producers* — see §9.2, with its cancel-or-queue-then-drain dialog. get-artwork is the scan workflow's last node, so it shares that admission. Because scan can overlap pure producers (§9.3), a CD-rip and a scan can run at the same time.

#### The constraint that decides the shape: a node boundary is a session boundary

A scan session (`Aurena.UI/IMediaScanConsumer.cs`, `IMediaScanSession`) holds a live DI scope, an EF change
tracker tuned for bulk ingest, and accumulated per-run state. **A node cannot hand any of that to the next
node** — separate scopes, no blackboard, and the workflow must survive a crash *between* nodes. So whatever
granularity the nodes have is also the granularity of sessions, of orphan pruning, and of scan-completion.

That sounds restrictive; it is what makes per-pool nodes *safe* rather than risky. Pruning correctness depends
only on "did **this** node's own walk finish" — per-node state, never carried — which is exactly the property
the engine's re-run-the-in-flight-node model preserves.

The migration is small because `IMediaScanConsumer.BeginScanAsync(scannedPoolIds, ct)` **already** parameterises
a run by pool set, and both sessions already scope pruning to it (`AlbumScanSession`, `RetroScanSession` — the
comments there record the bug that wiped a library on a single-pool scan). A per-pool scan is not a new
capability; it is the existing partial-scan path invoked N times.

#### Multi-pool: one workflow, N pool nodes — SETTLED (Damien, 2026-07-27)

| | Shape | Verdict |
|---|---|---|
| **A** | one `scan-library` node covering every pool → `artwork-scan` | Works and is the smallest diff, but the diagram shows one card for a multi-minute 58k-file scan, and a crash at pool 4 of 5 re-walks all five. Doesn't deliver this section's promise. |
| **B** | **one workflow: `scan-pool × N` → `scan-finalise` → `artwork-scan`** | **Chosen.** |
| **C** | N separate workflows, one per pool | Rejected — see below. |

**Why C is rejected.** It is the tempting reading of "pools are independent", so the reasons are worth keeping.
Separate workflows run **concurrently** under `SlotCount`, so two pools would write the same SQLite file at
once; today's serialisation is a property of `MediaScanCoordinator`'s single dispatch thread, and C silently
discards it. Reclaiming it with a shared exclusive key (`"library-scan"`) rebuilds a queue by hand and still
leaves the real problem: **there is no "last" workflow in a set of independent ones**, so `artwork-scan` has
nowhere to attach without a cross-workflow completion counter — precisely the state the engine deliberately
does not have (§5). One user action would also become N rows, N cancels and N independent faults.

**Why B works.** Nodes run strictly in order, one at a time, so serial pool processing is free and identical to
today's guarantee. What falls out of it:

- **Resume granularity becomes the pool.** A fault or crash at pool 4 resumes at pool 4; pools 1–3 are not
  re-walked. On a large library that is the main prize.
- **Progress is honest per node.** Each node counts its own pool (the existing count pass moves inside the node,
  scoped to one pool — the same total work) and reports `WorkflowNodeProgress.ForItems`. The overall bar is the
  engine's existing `(completed nodes + fraction) / node count`.
- **The pool set is fixed at submit**, which is correct: it *is* the user's tick-box selection, exactly as the
  export dialog's choice is fixed at submit.

**C is deferred, not closed.** Pools genuinely are independent, and parallel pool scanning is that shape. It is
blocked by one SQLite file and per-scope change trackers, not by the engine — revisit only if scan wall-time
becomes the complaint.

#### The chain

```
scan-pool(A) → scan-pool(B) → scan-pool(C) → scan-finalise → artwork-scan
```

| Node | Lives in | Parameters | Does |
|---|---|---|---|
| `scan-pool` | beside the coordinator (`Aurena.UI` today — see the open decisions) | `MediaPoolId` | opens one session per `IMediaScanConsumer` scoped to **this pool**, counts, walks, prunes that pool's orphans, saves, disposes |
| `scan-finalise` | same | `ImmutableArray<MediaPoolId>` | the genuinely once-per-run work: facet-index reconcile, `RetroLibraryLoadedEvent`, one `MediaLibraryScanCompletedEvent` per library |
| `artwork-scan` | `Album.Plugin/Artwork` | *(none)* | unchanged — already built |

`scan-finalise` earns its place because two follow-ons are library-wide rather than per-pool:
`AlbumTrackIndexer.ReconcileAsync` is a full facet reconcile, and `RetroLibraryLoadedEvent` drives a UI reload —
firing either N times is idempotent but wasteful, and the second is visibly flickery. The per-pool prune and the
incremental search indexing stay in `scan-pool`, where they are already correctly scoped.

**No new extensibility contract is needed.** `IMediaScanConsumer` already *is* the discovered-contribution
pattern (§17.3's shape, predating it), and already lives in an assembly plugins reference. A scanning plugin
joins by registering one, and its absence removes its source from the scan — no change.

#### Where artwork sits, and what that deletes

Today the sweep is triggered *by an event*: `AlbumsPluginViewModel` subscribes to
`MediaLibraryScanCompletedEvent` and submits an artwork workflow when `ItemsChanged > 0`. As the chain's last
node that indirection goes:

- `OnLibraryScanCompletedAsync` and the trigger are **deleted**.
- The `ItemsChanged > 0` gate goes with them — the node re-derives the missing set anyway, so a no-change
  rescan costs one query. **`ItemsChanged` then has no production consumer at all** and comes off the event.
- The Album tab keeps `SubmitArtworkScanAsync` for the standalone "fetch artwork" button: the same node,
  submitted as a one-node workflow. Two submitters, one node.

#### ⚠ Two preconditions in existing code — fix these first, red-first

Both are consequences of `artwork-scan` stopping being a workflow *of its own* and becoming a node *inside*
another workflow. Neither is caught by the current tests, and neither is optional.

**Neither is a live defect today** — nothing but the sweep itself contains that node, so there is no bug to
reproduce on `main`. They are preconditions: they must land **with or before** the scan slice, and a cold
session should not go hunting for a symptom that cannot yet occur.

**1. ✅ DONE (2026-07-28, with §18).** The Album tab's projection now filters on origin + current node, and
tracks its own id from `SubmitAsync`; only the Cancel *shape* gate (`NodeNames.Length == 1`) was left out,
because with the origin filter in place no scan workflow can reach `_artworkWorkflowId` — add it if the Album
tab ever submits a multi-node workflow containing the artwork node. The original text follows.

**1. The Album tab's projection would adopt the whole scan.** `AlbumsPluginViewModel.OnArtworkWorkflowStatus`
filters the status stream with `status.NodeNames.Contains(ArtworkScanNode.LogicalName)` — and a scan workflow
*contains* that node. So from the moment the scan starts, the Album tab would light its artwork affordance and
render the scan's `CurrentNodeFraction` under the message "Fetching artwork…", for the whole run. Worse,
`CancelArtworkScanCommand` would call `CancelAsync` on that id, so "stop fetching artwork" would **silently
abort the library scan**.

The filter asks *"does this workflow contain the artwork node?"* when it means *"is the artwork node the one
running?"*. Fix:

- **Project on the current node** — `status.NodeNames[status.CurrentNodeIndex] == ArtworkScanNode.LogicalName`.
  The indicator then lights when a scan *reaches* its artwork stage, which is the behaviour you want.
- **Offer Cancel only for an artwork-only workflow** (`NodeNames.Length == 1`), because cancelling a node
  cancels its whole workflow.
- **Track the id from `SubmitAsync`'s return value**, not by scraping it off the stream. The tab's own
  submission is authoritative; inferring it is what let the projection adopt a workflow that was never its own.

*On gating Cancel by "did this tab start it" instead.* An **in-memory** owner check was rejected — it has a
hole (a recovered artwork-only sweep is entirely safe to cancel but has no owner after a restart, so the tab
would show live progress beside a dead button). A **persisted** origin, Damien's follow-up, closes that hole
and is worth building for its own reasons — but as *identity*, not as the safety gate; see **§18**, and §18.3
in particular for why the cancel gate stays shape-based even once origin exists. Note also that withholding
Cancel here protects nothing on its own, since the Workflows tab already offers it on that row.

**2. The two artwork paths must share one exclusive key.** The standalone sweep is exclusive on
`"artwork-scan"`; a scan workflow exclusive on `"library-scan"` names a *different* key, so **the engine would
let both run at once** — a sweep from the Album tab overlapping the scan's own artwork node. That is the F1
hazard returning by another route: two sweeps double-fetching against one per-IP MusicBrainz budget and writing
the same cache files. A workflow has exactly one key, so both must name the same one; settle on a single shared
constant meaning "a library-wide sweep is in progress" and use it for the scan workflow *and* the standalone
sweep. Serialising a sweep against a scan is correct anyway — you do not want one during the other.

#### What transfers from today

The Scan tab becomes a **submitter + observer**, exactly as the Ripper tab and the artwork projection already are.

| Today | After |
|---|---|
| `ScanHubViewModel.StartScanAsync` → `_coordinator.ScanAsync(poolIds)` | build `scan-pool` nodes from the ticked pools → `SubmitAsync`, keep the `WorkflowId` |
| `_coordinator.Cancel()` | `IWorkflowEngine.CancelAsync(id)` |
| `IsScanning` / `IsCancelling` owned by a `try/finally` | projected from `WorkflowStatusChangedEvent`, filtered by id |
| `MediaScanStartedEvent` + `MediaScanProgressEvent` → `Total` / `Processed` | **both deleted** — the engine already reports item counts per node, and two progress channels means two truths (the rip slice's lesson). One production subscriber, one publisher; clean removal. |
| `MediaScanItemFoundEvent` → per-pool found lists | **unchanged** — it already carries `PoolId` |
| `MediaScanCoordinator`'s `Interlocked` start gate, `_cts`, `_ctsGate`, `Cancel()` | **deleted** — the engine owns concurrency and cancellation, and the Scan tab is the only production caller |

`MediaScanCoordinator` shrinks to what its name claims: a walker that dispatches a directory tree to consumers,
driven by a node rather than owning a run.

#### Errors have no return value in a workflow

`ScanAsync` **returns** `IReadOnlyList<string>` and the tab formats it into the banner. A node returns nothing to
its submitter — the submitter is long gone by the time it runs — so the errors must become an event: a per-pool
notification carrying pool id, errors and the tally, published by `scan-pool`, which the tab accumulates as it
goes. That is *better* than today (a pool's problems surface when they happen, not after the whole run), and it
lets `MediaLibraryScanCompletedEvent` shrink to a bare "this library's run finished" signal from `scan-finalise`.

#### Semantics: cancel, a missing pool, admission

- **Cancel** — the running node's session sees `ct.IsCancellationRequested`, skips pruning, and still saves
  partial work with `CancellationToken.None` (both sessions already do exactly this). Downstream pool nodes and
  `artwork-scan` show as `Skipped`. Identical to today's behaviour, now visible on the diagram.
- **A scan now survives a restart.** Recovery re-queues an interrupted scan on next launch — today's scan is
  simply lost. That is the feature working as intended, but the Scan tab cannot re-attach to a recovered run
  (the same gap the Ripper tab has), so it would churn the disk with nothing on the Scan tab explaining why.
  **This is why §18 (workflow origin) is sequenced before this slice.**
- **A pool that vanished or won't mount between submit and run** — `Succeeded` with a message, **not** `Faulted`:
  it is not an error, and faulting would strand `artwork-scan` behind it. Pruning must not run for it, which the
  existing `Directory.Exists` filter already ensures.
- **Admission** — the workflow takes an exclusive key, so two scans cannot overlap (replacing the `Interlocked`
  gate). That key must be the **same one the standalone artwork sweep uses** — see precondition 2 above, or the
  two artwork paths run concurrently. §9.2's fuller "exclusive against mutators, drain-or-cancel" still needs
  engine surface that does not exist — a workflow excluding a *class* of workflows rather than a key — so it
  stays deferred.

#### Decisions — ALL SETTLED 2026-07-28, none open

1. **`scan-finalise` is its own node.** Explicit, resumable, visible on the diagram, and it is the
   `album-finalise` precedent.
2. **The Scan tab keeps its progress UI and projects it** (Damien, 2026-07-28), as the Ripper tab does — its
   Total/Processed counter, per-pool found-rows and error banner all stay, driven by the engine's status stream
   filtered on `Origin` (§18) instead of by owning the run. `MediaScanStartedEvent` / `MediaScanProgressEvent`
   are still deleted: the engine already reports item counts per node, and two progress channels means two
   truths (the rip slice's lesson). `MediaScanItemFoundEvent` survives untouched — it already carries `PoolId`.
3. **Both new nodes live in `Aurena.UI`**, beside the coordinator. The project edge exists and `AURWF001` is
   satisfied because their parameters sit beside them. `MediaScanCoordinator` is not really UI and this slice is
   where that starts to show — **moving it stays scope creep, flagged and not done.**

**Still to do before/with the build: precondition 2** (the shared exclusive key) — it is the one precondition
that has *not* landed.

### 12.5 V1 observability — a read-only Workflows tab

V1 ships a **minimal, read-only "Workflows" tab** so a human can *confirm the engine is alive and doing work* — a durable, recoverable queue you can't see is a blind spot even in V1 (recovery resumes something on launch with no window into it). This is the *watch* half of the eventual unified view (§12.4); the *interactive cancel-everything / per-file* half stays V2 (§5.1). Scoped small on purpose: it observes, it does not act.

**Shape (follows the existing Scan tab exactly).** The Scan tab is a **host-owned** `MediaPluginViewModel` — a top-level tab that is *not* a plugin — registered in `Aurena.App/ServiceCollectionExtensions.cs` as `services.AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<ScanHubViewModel>())` and ordered via `Shell:PluginTabOrder` (by `PluginName`). The Workflows tab is the same:

- A host-owned `WorkflowsHubViewModel : MediaPluginViewModel` (lives in the host, e.g. `Aurena.App/Hosts/Workflows/`, *not* in the engine or a plugin — it consumes the engine's public read surface; the engine stays domain- and UI-agnostic, §5/§6).
- `PluginName`/`FriendlyName` = `"Workflows"`; **`Icon`** = a Phosphor `IconDescriptor` (`PackIconPhosphorIconsKind.FlowArrow` — alternatives `ListChecks` / `Queue`; settle in code, §15).
- The media-centric members are stubbed just as `ScanHubViewModel` does: `SupportsSearch => false`, `DetailsViewModel`/`SearchResultsViewModel` stay `null`, `PerformSearch`/`ScanForMedia` are no-ops.
- Registered singleton + a `Shell:PluginTabOrder` entry so it slots into the tab strip in a chosen position.

**What it shows (the four asks):**
1. **Queue count** — totals at the top: *N queued*, *M running* (and a small *Faulted* count if any need attention).
2. **Which are active** — an `ObservableCollection` of rows, one per in-flight/queued workflow: a friendly kind label ("Write tags — *«album»*", "Relocate — *«album»*") + its state (`Queued` / `Running` / `Failed` / `Faulted`, from the outcome vocab §2).
3. **The stage it's at** — the current node's logical name mapped to a friendly stage ("Writing tags", "Copying files", "Cleaning up") + a `step 2 of 4` node-index readout.
4. **Overall percentage** — a coarse per-workflow bar: `(completed nodes + current node's advisory fraction) / node count`, plus the node-internal *"file 7 of 40"* advisory line (§5.1). Progress is **advisory/ephemeral** (§7) — displayed, never persisted, re-derived on resume.

**Data flow (respects the UI-threading + bus rules).** The tab is off every engine lane, so it never reads engine state directly (`AURBUS002`). Instead the engine **publishes immutable notification events** on state change — submitted / node-advanced / progress-tick / completed — each carrying a deeply-immutable `WorkflowStatusSnapshot` (id, kind + friendly label, `ImmutableArray<string>` ordered node names, current index, current-node advisory fraction + "file X of Y", overall state; primitives/enums/`ImmutableArray` only, §3.4). These are **notifications**, not commands (no `IAppCommand` marker), and because the subscriber (the host tab) is concrete and cross-assembly from the engine, they are **integration events** — `public`, in `Aurena.Core/Events/Integration/` (the engine already references Core, §6; they can't live in `Aurena.Workflow.Abstractions`, which references ~nothing). `WorkflowsHubViewModel` derives from `ViewModelBase` and `SubscribeOnUi`s to them, mutating its `ObservableCollection` only on the UI thread — the announced-by-service pattern (a presenter derives from the service's events, never infers from its own input). A light throttle/coalesce on the progress-tick keeps a fast per-file loop from flooding the bus.

**No new persistence.** The tab is a pure projection of the ephemeral advisory stream + the queue the engine already holds (§11). Nothing here adds a column or a table. After a crash, the recovered/resumed workflows (§11) re-emit their state on relaunch, so you literally *watch recovery happen* — the strongest confirmation the durable half works.

**Read-only in V1.** No cancel/retry buttons yet. (Cooperative cancel exists in the node contract §7, but wiring a button to it — and per-file cancel — is the V2 interactive view.) *Superseded 2026-07-21 — the tab now offers per-row cancel/retry/delete; see `workflow-engine.md`.*

**Phase-1 payoff (why it lands with the dark engine).** With the unwired engine (§14) the queue is empty, so the tab shows an *empty state* + a live "engine running" heartbeat — which is itself the Phase-1 proof that the hosted service booted and the read surface is flowing. A debug/test **"enqueue a fake workflow"** action (fake nodes + fake descriptor, the same ones the Phase-1 harness uses) drives visible rows advancing through stages and percentages end-to-end, exercising the whole notification surface *before any real consumer exists*. That is the "confirm it's all working" surface, available from day one. *Retired 2026-07-27: the demo `DebugWorkflowNode` scaffolding and both test-mode enqueue buttons are deleted — five real consumers now exercise the surface, and the fakes that remain live in the test projects.*

**Also superseded — the tab draws a node diagram, not a stage readout.** Points 3 and 4 above describe a friendly stage name mapped by the host and a `step 2 of 4` line; as built, each row *is* a chain of node cards, and each card's label/description/icon are declared by the node's own `NodeIdentity` (the host's `WorkflowStageLabels` lookup was deleted). History is read back from the database rather than kept in memory. See `workflow-engine.md` → "Observability".

### 12.6 Encode-and-export a collection (designed 2026-07-21, ✅ BUILT)

The other half of Phase 3, and the feature §12.3's encode node and §13's copy-album-to-destination were both
built to compose into: **export any collection to a chosen folder, in a chosen encoding format.** This is the
user-facing version of the code-configured `AlbumExportService` (§13) — same engine, same nodes, a dialog in
front of it.

**The four collection types are already one surface.** `Album`, `PlaylistSnapshot`, `RetroTrackCollection` and
`PodcastFeed` all derive from `Aurena.Core`'s public `TrackCollection`, which exposes
`OrderedTracks : List<ITrack>`, and `ITrack` carries `FilePath`. So a *single* export service taking a
`TrackCollection` covers every type — no per-plugin export logic, and no new abstraction to invent. This is the
"they are all converted to an iterable collection" the feature was asked for, and it already exists.

**Scope of the first slice: albums, playlists, podcasts.** Retro is deferred — see below.

#### Workflow shape

One node, not two. `EncodeNode` already writes each source to an **arbitrary** destination path with `.part` +
atomic rename and skip-if-exists, so encoding *straight into* the destination folder is a complete export:

```
encode                       (transcode to the chosen profile, writing into the destination)
file-copy                    (the "keep original format" path instead — no transcode)
```

**Why not `encode → file-copy`.** The obvious composition — encode to temp, then copy out — buys resumability
against a flaky network destination, at the cost of writing every file twice and needing scratch space for a
whole collection. `EncodeNode`'s atomic-rename publish already means a torn write never looks complete, and a
re-run skips what landed, so a failed network export **resumes by re-running the node**. Two nodes are the
right answer only if a *slow* destination makes re-encoding the expensive half; revisit if that shows up in
practice, and note the seam is free — the copy node and its threshold-0 streaming path already exist (§13).

**Both paths are one node, chosen at submit.** "Keep original format" submits `file-copy`; anything else
submits `encode`. The dialog branches, the engine does not.

**Everything is computed at submit time**, per the rule the CD-rip slice settled on: no blackboard, so a node
cannot hand its successor a run-time value, and each node stays idempotent. Here it also has a *semantic*
payoff — the user exports the collection **as they saw it**, not as it might be some minutes later once the
workflow reaches the front of the queue. A track added to a playlist after submit is not silently included.

- **Resource key** `collection-export:{collectionId}:{destinationRoot}`, mirroring the existing
  `album-export:{albumId}:{destinationRoot}` (§13) — the same collection to two destinations overlaps freely.
- **Workflow name** `Export — {collection}`, so the Workflows tab row reads properly.
- **Re-export is a resume, for free.** Both nodes skip an output that already exists, so exporting twice to the
  same folder costs nothing and repairs a partial run.

#### Output layout and naming

A **flat list of encoded files** in the destination, optionally inside a subfolder named after the collection
(a dialog checkbox, default on). `Aurena.Core`'s `FileUtilities` already has every piece: `SanitizeFileName`
for the folder and file names, and `FormatTrackFileName(index, name, extension)` for `01 - Track name.flac`.
Names come from the **database entries**, not the source file names — the DB is the authoritative metadata,
and a library whose files are still named `track01.mp3` should not export that way.

**The number is the track's position in the collection, not its own track number** — a playlist draws from
many albums, where track numbers collide but positions cannot. That makes the names unique by construction,
so **no conflict resolution is needed** (an earlier draft of this section called for `ResolveNameConflict`;
it would never fire).

#### The dialog

Shared UI in `Aurena.UI`, one dialog for all collection types: encoding-profile dropdown (from the existing
`IEncodingProfileService`), a **"keep original format"** toggle that disables the profile dropdown, the
destination path with a Browse button, the collection-subfolder checkbox, and Submit/Cancel. Submit builds the
workflow and hands it to the engine; the Workflows tab owns everything after that.

**Browse uses Avalonia's `StorageProvider.OpenFolderPickerAsync`**, not a hand-built drive browser. A custom
browser was considered and rejected: the platform picker already gives drive enumeration, drill-in and
create-new-folder, it is what the other five folder-picking sites in the app use
(`MediaPoolsEditorView`, `RetroSettingsEditorView`, `RemoteWebSettingsView`, `TrackSplitterPluginView`), and it
is correct per-platform for free. Revisit only if kiosk mode makes a native dialog unusable on the Pi.

**Writability is verified before submit**, which is the one thing the picker does not tell us. The check is a
**write-and-delete probe** of a temp file in the chosen folder, deliberately not an ACL/permission inspection:
a read-only mount, a full disk, and a directory owned by another user all present differently per platform, and
the only claim we actually care about is "a file written here will land". Fail → the dialog says so and Submit
stays disabled, rather than a workflow faulting minutes later.

#### Assembly topology

One new project edge: **`Aurena.UI` → `Aurena.Workflow.Abstractions`**. Directionally sound (Abstractions
depends only on Core, so no cycle — §6) and it is what lets the dialog *and* the submitting service live in one
shared place instead of being copy-pasted into three plugins. The alternative — dialog in `Aurena.UI`, a
submitter per plugin — was rejected as three copies of the same node-building code.

**`EncodeNodeParameters` moves to `Aurena.Workflow.Abstractions` and becomes public**, exactly as
`AlbumDbStoreNodeParameters` and `WriteTagsNodeParameters` did for the CD-rip slice, and for the same reason:
the submitter is outside `AudioTransformation.Plugin`, and a plugin→plugin reference is a boundary violation.
The node *implementation* stays where it is; only the template crosses.

While there: `EncodeNodeRegistration`'s display description reads *"Encode the ripped audio to the chosen
format"*. Once export submits the same node that wording is wrong on half its uses — generalise it.

#### Deferred, and why

- **Retro collections need a render node first.** SID/MOD/AY files are not decodable by GStreamer's
  `decodebin` — they are *rendered* in-process by the vendored NostalgicPlayer engine (`RetroPcmProvider`), so
  the shared `IAudioEncoder` cannot touch them. The fix has an exact precedent: a `retro-render` node producing
  temp WAVs, then the existing `encode` node — structurally identical to `cd-rip → encode`, down to `encode`
  already reclaiming scratch WAVs from the temp directory. It is a slice of its own, not a line of glue. It
  also needs a **render-duration rule**, since a SID tune has no intrinsic length and loops indefinitely.
  Retro's context menu can still land in this slice with the export item absent.
- **Podcasts export downloaded episodes only.** An un-downloaded episode is a URL, not a file. Filtering is the
  whole fix, but the dialog must **say so** ("12 of 40 episodes downloaded") — silently exporting a subset of
  what the user selected is the kind of quiet wrong answer that gets noticed a week later. Fetching missing
  episodes first would need a download node and an answer for a dead feed URL mid-export; not now.

#### Context menus

Albums and podcasts already have one (`AlbumContextMenuButton`, `PodcastContextMenuButton`) — export is a new
`MenuItem` in each. **Playlists have no context menu yet** and need one built. Retro likewise, when its slice
lands.

#### As built (2026-07-21) — where this differs from the design above

Albums ship and are verified end-to-end. Three things changed in the building:

- **A `verify-sources` node leads every export**, displayed as **Source**. Damien asked for a step showing the
  encode drew from somewhere; rather than a card that only draws, it checks every source is still present
  before any work. Inputs are resolved at *submit* and read at *run*, so the library can move in between — the
  drift used to surface as a failure on file 7 of 11 with six files already written. It **faults** rather than
  failing (re-running cannot restore a deleted file; Retry resumes at the node once a person has), and takes
  explicit paths rather than a descriptor, because a descriptor would re-derive and paper over the drift.
- **Paths go through `IMediaPoolService.ResolvePath(track)`.** An earlier plan to change the service's contract
  so callers passed pre-resolved paths was dropped once `ResolvePath` was found — it maps an `IFileTrack`
  through its pool and passes anything else straight through, so no boundary change was needed.
- **The dialog previews every output file.** Damien's suggestion, and the guard the slice was missing: the two
  bugs that shipped (a track-less grid summary, and unresolved pool-relative paths) both presented as a dialog
  that looked entirely correct while being unable to export anything. An empty Files list is now their visible
  symptom.

---

## 12.7 Retro-collection export — phased (designed 2026-07-21, ✅ BUILT: R1–R4 all done)

Retro is deferred out of §12.6 because it is not one change. **Three separate problems**, only the third of
which is the one usually named:

1. **`RetroTrack` is not an `IFileTrack`** — its `MediaPoolId` is *nullable* — yet `RetroTrackSource` contains
   `if (track?.MediaPoolId is { } poolId && !Path.IsPathRooted(track.FilePath))`, so retro paths **can be
   pool-relative**. `ResolvePath` therefore passes them through unresolved and a retro export would find zero
   files: the *identical* bug that shipped for albums, already latent and waiting.
2. **Subsongs share a file.** `RetroRepository` keys tracks on `(MediaPoolId, FilePath, SubsongIndex)`, so one
   `.sid` can back many track rows. `WorkflowFileMapping` is source-path→destination-path with nowhere to put a
   subsong, which means **the copy path is not generally safe for retro**: a collection holding two subsongs of
   one file would copy that file twice under two names and lose the distinction. (An earlier note in this file
   suggested retro could ship copy-only first — that was wrong, and this is why.)
3. **The formats are not decodable by GStreamer.** SID/MOD/AY are *rendered* in-process by the vendored
   NostalgicPlayer (`RetroPcmProvider`), so the shared `IAudioEncoder` cannot read them at all.

### Decisions to settle before R2

- **Render duration — SETTLED (Damien, 2026-07-21): a zero duration REFUSES the export.** A SID tune has no
  intrinsic length and loops indefinitely, so the render has to be told when to stop, and
  `RetroTrack.Duration` is the only thing that knows. A duration of `0` does not mean "short" — it means the
  length was never established, almost always because the **HVSC song-lengths path is not configured**, or an
  **AY file carries no length in its header**. Both are fixable by the user, so the export must say so rather
  than guess.
  - **No default fallback.** Rendering an arbitrary three minutes of a tune whose real length is unknown
    produces a file that is silently wrong — truncated or padded with looped audio — and the user has no way
    to tell. Refusing is the honest answer, and the fix is in their hands.
  - **Gate at submit, not mid-run.** The duration is in the DB, so it is knowable before anything is queued.
    The dialog refuses and **names the cause** ("3 tracks have no known length — check the HVSC song-lengths
    path in Retro settings"), the way the unnamed-rip confirmation gates before a rip rather than faulting one.
  - **Distinct from the missing-file filter.** An un-downloaded podcast episode is legitimately absent and is
    quietly excluded from the count; a zero-length retro track is a *configuration fault* and must block the
    export, because silently dropping it would hide the very problem the user needs to fix.
  - **The render node faults on it too**, as a guard — a recovered or retried workflow can reach the node after
    the DB has changed underneath it, and nothing should ever render an unknown length.
- **Which subsong.** Each track row already carries its `SubsongIndex`, so the render is per-row rather than
  per-file — but that has to be carried in the node's parameters, which is what rules out reusing
  `WorkflowFileMapping` unchanged.
- **Whether "keep original format" is offered at all for retro.** Simplest honest answer is **no** — hide it,
  since a copy cannot express a subsong. Revisit only if single-subsong collections turn out to be the norm.

### Phases

Each phase is independently buildable, testable and committable, so the work can span sessions.

**R1 — Make retro paths resolvable.** ✅ **DONE (2026-07-21).**
`RetroTrack` now implements **`IFileTrack`**, explicitly: `MediaPoolId IFileTrack.MediaPoolId => MediaPoolId ?? default`.
The stored id stays nullable for a track outside any pool, and `default` is exactly what `Resolve` reads as
"no such pool", so such a track comes back untouched rather than combined with an unrelated root.
`RetroTrackSource` had been hand-resolving (`if (track?.MediaPoolId is { } poolId && !Path.IsPathRooted(...))`)
because it was the only caller that could; it now calls `ResolvePath` and the hand-rolled lookup is deleted —
`ToAbsolutePath` already leaves a rooted path alone, so the is-it-relative check was redundant too.
Guarded by `RetroTrackPathResolutionTests` (5), which fail to **compile** without the interface — the strongest
form of load-bearing. Nothing else changed: no UI, no export wiring.

**R2 — The renderer seam.** ✅ **DONE (2026-07-21).** *(no workflow involvement)*
`IRetroRenderer` / `NostalgicPlayerRetroRenderer` (`Engine/RetroRenderer.cs`) over the existing
`RetroPcmProvider`: render (file, subsong, duration) → a 16-bit PCM WAV on disk, mirroring how `IAudioEncoder`
was introduced for the rip. The zero-duration refusal is implemented and gated before any file is created; the
final chunk is trimmed to the exact byte budget, a 10s stall guard fails loudly, and a partial WAV is deleted
on failure so a fragment never reaches the encode as if complete. Verified on real SID, AY, MOD and XM files,
opt-in via `AURENA_RETRO_FIXTURE` + `RetroFixtureRequiredFactAttribute` (mirrors `DiscRequiredFact`, so a
machine without a tune skips rather than silently passes); tests assert non-silence, not merely byte count.
Along the way this surfaced the R1 pattern a second time: `NostalgicPlayerBootstrap.Initialize` was called
only by `RetroMediaLibrary` on load, so SID/AY renders would have failed in a workflow recovered before the
library loaded, while MOD/XM passed. The renderer now initialises it itself — **`RetroAgentRegistry.CreateAgent`
is the more general home, and `RetroScanService` still depends on load order; worth closing in R3/R4.**
Note SID renders at roughly realtime, so per-item progress matters for a large collection.

**R3 — The `retro-render` node.** ✅ **DONE (2026-07-21).**
`RetroRenderNode` in `RetroFormats.Plugin`, with `RetroRenderRequest(SourcePath, SubsongIndex, Duration,
DestinationWavPath)` per item — the retro-specific shape, precisely because `WorkflowFileMapping` cannot carry
a subsong; a test pins two subsongs of one file rendering to two WAVs. Mirrors `CdRipNode` throughout:
idempotent (existing WAV → skip without re-rendering), `.part` + atomic rename, per-item progress, and
`RollbackAsync` deleting the scratch, since a rendered collection is pure scratch that would otherwise sit in
a tmpfs. Faults rather than throws on a zero duration (the recovery-path guard above) and on a source that has
vanished since submit. Registered on every platform — the node resolves only `IRetroRenderer`, which is
in-process everywhere, so unlike `cd-rip` there is nothing host-specific to gate on. The registry's node
factory is **lazy**, so its DI wiring gets its own tests: without them the plugin boots clean and fails only
when the user finally exports, which no startup log would catch. The scratch directory itself is computed at
submit time, as `CdRipSubmissionService` does — that lands with R4.

**R4 — Wire retro into export.** ✅ **DONE (2026-07-21).**
`RetroExportContributor` (`ICollectionExportContributor`) is retro's export half: `CanContribute` claims a
`RetroTrackCollection`, and `Prepare` builds the `retro-render` node (one `RetroRenderRequest` per row,
carrying the subsong) plus the positional scratch-WAV paths the encode then reads. The already-generic
`CollectionExportService` needed **no change** — it asks the contributors and, finding one, submits
`verify-sources → retro-render → encode` with `DeleteSourcesAfterEncode: true` (derived from "a producer made
the sources"). `verify-sources` still checks the tracks' **own** files, not the scratch that does not exist at
submit.

Three refinements landed with it:
- **Zero-duration refusal at submit.** A new contract member `ICollectionExportContributor.DescribeExportBlock`
  returns a named reason ("*N* tunes have no known length — check the HVSC song-lengths path in Retro
  settings") or null; retro flags any exportable track with a non-positive duration. The service surfaces it,
  and the dialog shows it and disables Submit — the refusal named before submit, with the render node's own
  fault kept as the recovery-path guard.
- **"Keep original format" is suppressed for retro, and derived, not declared.** The service reads it as "no
  contributor claimed the collection" (a produced collection cannot be copied as-is — a copy has nowhere to put
  a subsong), so it needed no second contract member. The dialog hides the toggle entirely rather than
  showing it disabled.
- **The retro grid gained a context menu (it had none).** A new `RetroContextMenuButton` on the tile overlay
  renders `RetroCollectionViewModel.ContextActions` — purely the contributed `ICollectionContextAction`s, built
  in code-behind exactly as `AlbumContextMenuButton` does. The button hides when nothing is contributed, so no
  AudioTransformation.dll → no "Export…" entry. A shared `Aurena.UI.CollectionContextActionViewModel` renders a
  contributed action (hydrating the full collection on demand via `RetroCollectionLoader`), so retro did not
  copy Album's action-VM. The same button also sits in the **track-list header's artwork overlay** (mirroring
  the album detail view): `RetroTrackListViewModel` exposes a `CurrentCollectionViewModel` built from the open
  collection, so the menu is reachable both from the grid tile and from inside an open collection. Guarded by
  `RetroExportContributorTests` (subsong-per-row, positional scratch, zero-duration refusal) and
  `CollectionExportServiceTests` (the producing chain + `PolicyFor`).

**Not a phase, but worth stating:** after R4 the retro chain has three cards and reads
`Source → Render → Encode`, which is the shape the rip chain already established for "produce scratch from a
non-PCM source, then encode it".

---

## 13. Reconciliation, orphan handling, library hygiene

**Orphan-GC is dropped.** It was a backstop for a *non-recoverable* procedure; once `cleanup` is a node in a *recoverable* workflow, its failure is handled by machinery we already have — transient fail → `Failed`/retry; crash before/during → launch recovery resumes at cleanup; persistent fail → retry ceiling → `Faulted`, surfaced to the user. No failure mode leaks a folder *silently*, so the backstop is redundant.

**The existing reconciliation engine coexists with zero coupling.** `Aurena.Infrastructure/Data/Reconciliation` (the `ReconciliationQueue` / `ReconciliationProcessor` / `PendingReconciliation` on the kernel `AurenaContext`) does exactly one thing today: keep the **smart-playlist facet index** (`ITrackIndex`) eventually-consistent with the album library. `AlbumTrackIndexer` pushes facets inline on album events; the reconciliation queue is only hit in the *catch block* on failure, with a 2-minute sweep, backoff, and a poison cap. This stays exactly as-is; the workflow engine does not touch it, and index updates do **not** become workflows.

**The dividing line (reusable rule for "should X be a workflow?"):**
- **Workflow** = a user-initiated operation with its own identity, needing ordering/locking/recovery as a unit (album move, encode, delete, or a user acting on a hygiene orphan). Heavy, discrete; the user cares about each.
- **Reconciliation / inline projection** = a decoupled reactive side-effect keeping a derived read-model in sync — inline on the happy path, durable retry on failure, no resource semantics.
- Retry is a *property* both share, never a reason to merge the *machinery*. The line held under pressure from both directions: cleanup-on-failure → a workflow node (discrete op); index update → reconciliation (reactive projection).

**Library hygiene** (out-of-band orphans: files a user or external process put on disk that the app never tracked) is a **separate, future, user-facing audit** — like Engine A's: scan the pools, **list** items with no DB entry, and let the **user** decide (import / delete / ignore). It is advisory, never an automatic delete. When the user acts on a listed orphan, that action is itself just another workflow (a delete/import workflow) submitted to the engine — so library hygiene is a future *producer* of workflows, needing zero internal engine awareness. Not V1.

---

## 14. Build strategy and phasing

**Dark build, then incremental wire-up** (strangler-fig / parallel-run). Write the whole engine so it exists in Aurena, compiles, and is reviewed as a self-contained unit — but **completely unwired** — then reroute existing functionality in controlled steps. The locked dependency direction (§6) makes this natural: the engine is written entirely against interfaces, so it is *complete* with no consumer; integration is just supplying and registering implementations.

- **Reviewable, not merely compiling.** Phase 1 ships with its own **test harness** driving the whole engine via fake nodes + a fake descriptor: the queue + bounded concurrency, admission (§9), persist-then-replay recovery + rollback (§11), retry/`Faulted`. During the dark phase the test project is the engine's *only* consumer, driving the same public surface real consumers will use. Internals are reached via `InternalsVisibleTo`, so tests never justify widening visibility.
- **Unwired = runtime no-op.** No consumers → empty queue → the hosted service starts and finds nothing; the DbContext migration creates empty tables. The dark engine merges to `main` with zero behavioural risk — that is what lets it land before integration.
- **Integration seams (the controlled switches for Phase 2+):**
  1. the album-save insertion point (commit metadata + enqueue the relocation workflow),
  2. `IFileCollectionDescriptor` impls in Album/Retro,
  3. the pointer-flip command + its Album-lane handler,
  4. node registration (into the logical-name registry),
  5. enabling the hosted service to actually process,
  6. the read-only Workflows tab subscribing to the engine's `WorkflowStatusSnapshot` notifications (§12.5) — wired in Phase 1, fed by the debug enqueue until Phase 2 supplies real workflows.
- **Phases:**
  - **Phase 1** — the complete dark engine (`Aurena.Workflow.Abstractions` + `Aurena.Workflow` + tests) **plus the read-only Workflows tab** (§12.5) and a debug "enqueue a fake workflow" action. One reviewable unit, tested, inert — but *observable*: the tab + fake enqueue let you watch rows advance through stages/percentages and watch recovery on relaunch, confirming the whole read surface before any real consumer exists.
  - **Phase 2** — **replace the whole album-save system** (§12.1–12.2): the write-tags node (wraps `AlbumTagWriter`, safe-to-overlap, keeps the optimistic `AlbumSaveConflictGate`) **plus** relocation (`copy → pointer-flip → cleanup`) for a rename — one system, since a rename does both. Fold in **both** the bespoke `WriteTagsWorkflow` orchestration **and** `Album.Plugin/Albums/AlbumFolderSyncService.cs`; `Podcast.Plugin/Files/FileCopyService.cs` reroutes onto the same generic copy node.
  - **Phase 3** — **encoding** (§12.3), starting with the CD-rip encode node (wraps the existing GStreamer pipeline in `AudioTransformation.Plugin`).

  Each Phase-2+ change reroutes one path **and deletes the old code it replaces** (net-shrinking, keeping the right side of CLAUDE.md's "a change that only adds is suspect").

**CLAUDE.md tension, pre-empted:** a whole unwired engine trips the "delete code nothing runs" and "public must name an out-of-assembly consumer" rules (including cloud reviews). This is expected: it is genuinely *new capability*, so Phase 1 grows the codebase and reads as dead code until wired. Keep visibility honestly scoped even while dark — `internal` stays internal; `public` only where a *named future* consumer (host wiring, a plugin implementing a descriptor) will attach. The doc + this phasing are the commitment that closes the "no caller yet" gap; each Phase-2+ change shrinks it.

---

## 15. Details to settle in code (not architectural forks)

- Exact SQLite column shapes and indices for the three table groups (§11); the migration.
- The retry-ceiling number and backoff (the ancestors used 5 attempts for reconciliation; pick a value, possibly per-node-kind).
- Cancel/abort plumbing into a running copy (cooperative cancellation token through the copy loop).
- The provisional assembly names (`Aurena.Workflow`, `Aurena.Workflow.Abstractions`).
- The bounded-concurrency slot count `N` (and any per-kind cap, e.g. "≤2 encodes"); how the exclusive/busy state is derived from in-flight workflows (§9, §11).
- Workflows tab (§12.5): the tab icon (`FlowArrow` vs `ListChecks` / `Queue`) and its `Shell:PluginTabOrder` position; the friendly stage-label map (logical node name → "Writing tags" / "Copying files" / …); the progress-tick throttle interval; the exact overall-% formula; the shape of `WorkflowStatusSnapshot` and its notification events.
- Collection export (§12.6): whether the destination + last-used profile persist between exports (likely yes — re-exporting to the same drive is the common case); whether the subfolder checkbox's default is remembered; what the dialog shows for a collection with **no** exportable files (an empty playlist, a podcast with nothing downloaded) — Submit disabled with a reason, rather than a workflow that succeeds having done nothing; whether `ResumableCopyThreshold` should drop to 0 on the copy path when the destination looks like a network mount, as `AlbumExportService` already hardcodes.

---

## 16. Decision log (why this shape)

| Decision | Rationale |
|---|---|
| Linear, barrierless; per-item work serial inside a node | No parallel branches ⇒ nothing to join; keeps recovery a single node index |
| Bounded-concurrency queue (N slots), event-driven | Throughput for rips/encodes without swamping the CPU; N is also the transcode throttle; no polling |
| Admission = safe-to-overlap vs must-be-exclusive (no general lock) | Single-user → conflicts rare; a tiny exclusive set (scan, relocation) + the existing optimistic gate covers what an RW lock did, far smaller |
| Scan exclusive vs *mutators*, concurrent with *producers* | Move-under-read / torn-read must be prevented; a producer into a new isolated folder is invisible + directory-keyed, so safe to overlap |
| Producers write an upfront placeholder entry (directory-keyed) | The entry *is* the anti-duplicate claim; verified scan resolves by `(pool, relative dir)`; no temp dir / folder-claim |
| Nodes: filesystem direct, domain writes via command-to-lane | Respects `AURBUS002`; album data stays owned by the album plugin |
| Persist logical def + node status; rehydrate via registry | Recovery can't crash on a renamed type; def/status split enables resume |
| Idempotent self-verifying `Start`; re-derive from filesystem | No per-item engine state; more robust than a persisted copied-list |
| Recovery = resume-or-rollback+fail | Resumable node resumes; a can't-resume producer (rip, disc gone) rolls back its partial + placeholder entry and fails cleanly |
| Metadata sync, files async (only when layout changes) | Snappy save UX; heavy work is the recoverable part; consistency preserved by the pointer lagging the disk |
| Orphan-GC dropped; reconciliation coexists; library hygiene separate | Recoverable cleanup subsumes the backstop; index-repair is a different concern; auto-delete is never right for user files |
| Dark build then incremental reroute | Review the engine whole and inert; wire up one controlled, net-shrinking step at a time |
| Export is **one** node (encode straight to the destination), not `encode → file-copy` | The encode node already writes to an arbitrary destination atomically and skips completed outputs, so a failed export resumes by re-running it; two nodes would write every file twice and need scratch for a whole collection, to buy resumability the atomic publish already provides |
| Export computes its file list at **submit**, not at run time | Matches the no-blackboard rule that keeps nodes idempotent, and means the user exports the collection *as they saw it* — a track added to a playlist after submit is not silently swept in |
| Export names files from the **DB**, not the source file names | The DB is the authoritative metadata; a library still holding `track01.mp3` should not export that way. `FileUtilities` already sanitises, numbers and de-collides |
| Destination picked with the **platform** folder picker + a write-probe | Drives, drill-in and create-folder come free and per-platform-correct, matching the app's five existing picker sites; a write-and-delete probe is the only writability test that is true across mounts, quotas and ownership |
| Retro export deferred behind a `retro-render` node | Retro formats are rendered by the vendored NostalgicPlayer, not decodable by GStreamer — the shared encoder cannot touch them. `retro-render → encode` mirrors `cd-rip → encode` exactly, but is its own slice (and needs a duration rule for looping tunes) |
| Read-only Workflows tab in V1 (defer only interactive cancel) | A durable, recoverable queue you can't see is a blind spot even in V1; read-only count/active/stage/% is cheap on the existing `GetProgress` + queue/status, reuses the host-owned-tab pattern (Scan), and — with a debug enqueue — becomes the Phase-1 "confirm it's working" surface (incl. watching recovery on relaunch) |

---

*Fuller session-by-session rationale (including the reference-code findings and the discarded options — strict write-priority, subsume, coarse locking, the OrphanFolder reconciliation Kind) lives in the project memory under `workflow-engine-file-copy-plan`.*

---

## 17. Plugin-boundary drift and the Extensibility refactor (designed 2026-07-21, ✅ COMPLETE — all 6 steps)

Planning R4 (retro export) surfaced that the boundary rules in **§6** had been broken four times during
implementation. This section records the finding, the sharpened rules, and the target design. R4 was blocked
on this refactor — wiring retro export under the then-current pattern would have moved "subsong" into the
engine.

> **STATUS: complete (2026-07-21).** All six steps in §17.7 are done, R4 included.
> `Aurena.Workflow.Abstractions` ended at **19 types, naming no domain concept**, and the rule is now
> build-checked by **AURWF001** rather than left in prose. The finding below is kept for the reasoning.

### 17.1 The finding

`Aurena.Workflow.Abstractions` holds 23 types. Nineteen are correct — engine abstractions, plus the parameter
types for the three nodes that genuinely live in the engine (`file-copy`, `verify-sources`, and the explicit
mapping payload the engine's own descriptor provider consumes).

The other four are node parameters for nodes that live in **plugins**:

| Type | Whose node it is |
|---|---|
| `AlbumDbStoreNodeParameters` | `Album.Plugin` |
| `WriteTagsNodeParameters` | `Album.Plugin` |
| `AlbumFinaliseNodeParameters` | `Album.Plugin` |
| `EncodeNodeParameters` | `AudioTransformation.Plugin` |

So the engine's shared surface knows what an album is — directly contradicting §6's "the engine never knows
what an album is". `CdRipSubmissionService` (in `AudioTransformation.Plugin`) constructs all three Album
parameter types; its comment truthfully says it needs no reference to `Album.Plugin`, but only because Album's
vocabulary was moved into the engine instead.

**Why it drifted, and why more prose rules would not have helped.** The rule-in-practice was "hoist a
parameter type when another plugin must construct it". That is locally reasonable every single time, which is
why it passed review on four occasions — and globally corrosive, because each cross-plugin chain moves one
more domain concept into the engine. §6 already forbade the outcome; what was missing was a *positional test*
and *enforcement*, not more wording.

### 17.2 The sharpened rules

- **R1 — A node's parameter type lives with its node.** It belongs in `Aurena.Workflow.Abstractions` **iff**
  the node it configures lives in the engine. Positional, mechanical, and **analyzer-enforceable** — this is
  the one that would have caught the drift on day one.
- **R2 — Plugins never reference each other.** Anything two plugins share sinks to a contract below both,
  expressed in shared vocabulary (`TrackCollection`, `ITrack`, primitives) — never a plugin's domain type.
- **R3 — Cross-plugin chains are assembled from contributions, not hardcoded.** A submitter never constructs
  another plugin's node parameters. It asks for a contribution and receives a built `WorkflowNodeDefinition`,
  whose parameters stay `internal`.
- **R4 — Contributions are discovered, and empty is a valid answer.** No contributor → the feature is absent →
  the menu entry does not appear. This is what makes R3 degrade gracefully rather than throw, and it is the
  concrete form of "a plugin's absence removes functionality, never correctness".

### 17.3 `Aurena.Extensibility`

A new assembly above `Core` + `Workflow.Abstractions`, below plugins. **Charter, to be stated in the csproj:**

> Contracts by which one component contributes a capability to another's feature, without either referencing
> the other. Implementers and consumers may be plugins, the host, the engine, or tests. **Contracts only — no
> implementations, no behaviour.**

It cannot live in `Aurena.Core` (these contracts return `WorkflowNodeDefinition`, and
`Workflow.Abstractions → Core`, so Core referencing it would cycle). It must not live *in*
`Workflow.Abstractions` — that is the leak being closed. `Aurena.Plugins.Abstractions` was rejected as a home:
it is marked `IsAotCompatible` and deliberately dependency-free so a headless host can load service-only
plugins, and adding Core + Workflow references would erode that on purpose-built ground.

Named for purpose rather than form: "Contracts"/"Contributions" describe the shape but answer neither *what
does this do* nor *why does it exist*. "Extensibility" answers "may I put this here?" with a real filter (is
it an extension point?) where "Contracts" always answers yes. `Interop` was rejected — it reads as COM.

Contents (initially two interfaces):

- **`ICollectionExportContributor`** — `CanContribute(TrackCollection)` plus a `Prepare(tracks, scratchDir)`
  returning zero-or-more producer `WorkflowNodeDefinition`s and the source paths the encode/copy step should
  read. Album/Playlist/Podcast return no node and their own paths; Retro returns `retro-render` and the
  scratch WAV paths, its parameters staying internal.
- **`IAlbumIngestionContributor`** — how the CD-rip chain obtains its album nodes. AudioTransformation says
  "store this ripped album"; `Album.Plugin` returns the db-store / write-tags / finalise definitions. No
  `Album.Plugin` → no rip destination → rip unavailable.

### 17.4 Export ownership — SETTLED (Damien, 2026-07-21)

**Export belongs to `AudioTransformation.Plugin`, wholesale**: the submitter, the dialog, its view-model, and
the context-menu entry. Removing `AudioTransformation.dll` removes both CD Rip and Export; the workflows that
survive are Album's own (`AlbumSaveWorkflow` relocation and `WriteTagsWorkflow`).

Accepted consequence: "keep original format" is a pure file copy needing nothing from the plugin, yet it dies
with it. The alternative — checking whether `encode` is registered and degrading to copy-only — was rejected
as permanent complexity for a configuration that will not ship (~3 users, all with the plugin). Revisit only
if a headless build ever wants copy-only export.

**This is what lets encoding stop being shared at all.** The only external consumers of
`IEncodingProfileService` / `EncodingProfileItem` / `EncodingFormat` are the export dialog (moving into the
plugin) and `AlbumGridItemViewModel` (which stops orchestrating export and merely renders contributed context
actions). Afterwards all three — plus `ExportCollectionOptions` — become `internal` to
`AudioTransformation.Plugin`. No `Aurena.Application`-style assembly is needed for them.

### 17.5 `AlbumExportService` — SETTLED: delete

`IAlbumExportService` / `AlbumExportService` / `AlbumExportDescriptorProvider` / `AlbumExportPayload` and
`AlbumExportServiceTests` are **removed**, not migrated. Despite the earlier "live functionality" assumption,
the service has **no callers** — only a DI registration and its own test. Its comment describes a
code-configured entry point for "a command handler, a scheduled sync, a future encode-and-export operation",
none of which exist. The unified export path covers the use case; keeping a second one guarantees drift.

### 17.6 Also required

- **`ICollectionContextAction`** in `Aurena.UI` — the collection-level sibling of the existing
  `ITrackContextAction`. AudioTransformation contributes "Export…"; the four collection plugins render
  whatever is contributed, referring to export nowhere. This is what makes "no DLL → no menu entry" fall out
  automatically (R4 above) instead of being coded per plugin.

### 17.7 Sequencing

Each step builds and ships green:

1. `Aurena.Extensibility` created with its charter; the two contributor contracts defined. ✅ **DONE
   (2026-07-21).** The charter is a comment at the top of the csproj, including why the three rejected homes
   were rejected. `ICollectionExportContributor` (+ `CollectionExportContribution`) and
   `IAlbumIngestionContributor` (+ `AlbumIngestionRequest` / `AlbumIngestionTrack` / `AlbumIngestionNodes`).
   Two shapes were settled while writing them:
   - **Export sources are positional**, aligned with the track list handed to `Prepare` — not keyed by track
     or by path. Outputs are already named by position (playlist track numbers collide), and a retro
     collection backs several tracks with one file, so a path is not a unique key there.
   - **Album ingestion returns two groups, `ClaimNodes` + `CompletionNodes`**, because the requester's own
     audio-producing nodes go *between* them (§9.3's store-before-any-byte-lands). `AlbumIngestionRequest`
     carries no `AlbumId`: the id is Album's to mint, and the requester only needed it today because it was
     building Album's nodes itself. The scratch key it used the id for becomes its own concern in step 3.

   Nothing references the new assembly yet — **step 2 must add the host `ProjectReference`** (plugins
   reference shared assemblies `Private="false"`, so the host is what puts the DLL in the output).
2. `ICollectionExportContributor` + export moves into `AudioTransformation.Plugin` (service, dialog,
   view-model); `EncodeNodeParameters` → `internal`; encoding contracts → `internal`. ✅ **DONE
   (2026-07-21), with step 4's `ICollectionContextAction` folded in.**

   **Steps 2 and 4 turned out to be one step.** `Album.Plugin` was the only export consumer and consumed all
   of it — `AlbumContextMenuButton` opened `ExportCollectionDialog`, `AlbumGridItemViewModel` held
   `ICollectionExportService` + `IEncodingProfileService` and orchestrated the flow. Since plugins never
   reference each other, export could not move into `AudioTransformation.Plugin` until Album stopped
   orchestrating it, which is what step 4 was for. Keeping the boundary meant either merging them or shipping
   an intermediate commit with export unreachable from the UI; merging won (Damien, 2026-07-21).

   What moved: `CollectionExportService`, `ExportCollectionOptions`, `ExportCollectionDialog{,ViewModel}` and
   the three encoding contracts (`IEncodingProfileService` / `EncodingProfileItem` / `EncodingFormat`) out of
   `Aurena.UI` into the plugin, all now `internal`; `EncodeNodeParameters` out of
   `Aurena.Workflow.Abstractions` into `AudioTransformation.Plugin.Workflow`, `internal`. `Aurena.UI` retains
   no export or encoding surface at all; `Workflow.Abstractions` is down to 22 types from 23.

   `ICollectionContextAction` (+ `CollectionContextInfo`) is `Aurena.UI`'s new public contract, modelled on
   the `IAlbumContextAction` extension point Album already had internally. `ExportCollectionAction` is the
   only implementation, and it is now the only way to reach export. Three shapes worth recording:
   - **`CanExecute` takes a bare `TrackCollection`, `ExecuteAsync` a `CollectionContextInfo`.** The asymmetry
     is the point: `CanExecute` is called to *draw* the menu and must cope with the grid's track-less
     summaries, while `ExecuteAsync` gets the hydrated collection plus the attribution and item noun a
     `TrackCollection` cannot supply for itself. `AlbumGridItemViewModel.HydrateForContextActionAsync` does
     the loading, deferred into the command so a grid of a thousand albums does not load every one to draw a
     menu. `AlbumGridItemContextActionTests` pins exactly this (a contributor must not receive the track-less
     snapshot) — it is the old `AlbumGridItemExportTests` property, restated against the new seam.
   - **No contributor is the normal case for export, not an absent feature.** An album, playlist or podcast
     already has its files on disk, so `CollectionExportService` falls back to resolving the tracks' own
     paths. Having those three plugins each implement `ICollectionExportContributor` to say the same thing
     would be three copies of one answer. Only a collection that must *produce* its audio contributes — which
     is retro, at R4, and today there are zero implementations.
   - **`verify-sources` runs against the tracks' own files, never the contributor's source paths.** For a
     producing collection the encode reads scratch that does not exist at submit; what is worth verifying is
     that the originals are still where the library says. `DeleteSourcesAfterEncode` is then derived — true
     exactly when a producer made the sources — rather than being another thing a submitter can get wrong.

   Deferred to R4 as designed: suppressing "keep original format" for retro. Adding the flag now would mean
   an always-false parameter with no implementation behind it.
3. `IAlbumIngestionContributor`; the three Album parameter types → `internal`. ✅ **DONE (2026-07-21).**
   `AlbumIngestionContributor` (in `Album.Plugin`) implements the contract: it mints the `AlbumId`, maps the
   request's `AlbumIngestionTrack`s to its own `AlbumDbStoreTrack`s, and returns the db-store definition as
   `ClaimNodes` and the write-tags + finalise definitions as `CompletionNodes`. `CdRipSubmissionService` no
   longer constructs any album node's parameters — it computes the directory and file names, describes the
   album in an `AlbumIngestionRequest`, and slots its own `cd-rip → encode` pair between the returned halves
   (`ClaimNodes.AddRange(producer).AddRange(CompletionNodes)`). `AlbumDbStoreNodeParameters` (+
   `AlbumDbStoreTrack`), `WriteTagsNodeParameters` and `AlbumFinaliseNodeParameters` moved out of
   `Aurena.Workflow.Abstractions` into `Album.Plugin`, beside their nodes, all `internal`; the abstractions are
   down to **19 types, naming no domain concept**. Two shapes settled while building:
   - **The submitter's scratch key is its own concern now.** The temp-WAV directory used to be keyed on the
     album id; the id is the contributor's to mint, so the submitter keys scratch on a fresh `Guid` — still
     unique-per-submission and baked into the persisted parameters, which is what a resumed workflow needs.
   - **The `AudioTransformation.Plugin.Tests` decoupled from Album's internals.** `CdRipSubmissionServiceTests`
     asserts the resolved directory via a recording fake `IAlbumIngestionContributor` (which captures the
     request) rather than reading `AlbumDbStoreNodeParameters`, and `RipProgressProjectionTests` names the
     `"album-db-store"` / `"write-tags"` logical strings as data — neither test can see Album's now-internal
     parameter types, which is the boundary working. Album.Plugin 345 tests green; the two failing
     `GStreamerAudioEncoderTests` are a pre-existing native-GStreamer-absent environment issue, unrelated.
4. ~~`ICollectionContextAction`; menu entries become contributions; `AlbumGridItemViewModel` sheds its export
   orchestration.~~ Done as part of step 2, above. The remainder — deleting `AlbumExportService` and friends
   (17.5) — is ✅ **DONE (2026-07-21).** The no-callers finding was re-confirmed against the code first:
   `IAlbumExportService` / `AlbumExportService` / `AlbumExportDescriptorProvider` / `AlbumExportPayload` and
   both test classes are gone, along with their two DI registrations. Nothing else referenced the
   `"album-export"` descriptor key, so the key goes with them. Album.Plugin.Tests drops 347 → 345.

   *Only theoretical risk:* a workflow persisted mid-copy under the `"album-export"` descriptor key would no
   longer resolve on recovery. Nothing could have created one — the service had no callers — so this is noted
   rather than migrated.
5. The **R1 analyzer**, added once nothing violates it. ✅ **DONE (2026-07-21).**
   `WorkflowNodeParameterLocationAnalyzer` (**AURWF001**, `Aurena.CodeGeneration`) flags a `WorkflowNode<T>`
   declared outside the engine whose parameter type `T` lives in `Aurena.Workflow.Abstractions`. The check is
   positional and single-compilation: a plugin references the abstractions, so the analyzer sees both the node
   (local) and where `T` is declared, and the engine assembly (`Aurena.Workflow`) is exempt because its own
   nodes' parameters — `file-copy`, `verify-sources` — are the ones that legitimately live there. It reaches
   every plugin through the analyzer reference `Plugins/Directory.Build.props` already adds. Added only after
   confirming the whole solution builds clean under it (step 3 had removed the last violation); a throwaway
   plugin node deriving `WorkflowNode<FileCopyNodeParameters>` was used to confirm it goes red with the right
   message before being deleted. Because a plugin cannot reference another plugin, the abstractions are the
   *only* place a plugin node's parameter type could leak to, so this one rule covers the whole surface. There
   is no analyzer test project in the repo (the house convention proves an analyzer by the solution building
   under it); this one follows suit.
6. **Then R4** — retro export becomes a contributor implementation plus a context menu that already works.
   ✅ **DONE (2026-07-21).** As designed, `CollectionExportService` needed no change — a `RetroExportContributor`
   plus the new retro context menu wired it in. The two refinements the design called for (a submit-time
   zero-duration refusal, and hiding "keep original format") landed as one new contract member
   (`DescribeExportBlock`) and a service-derived flag. Full detail — including the shared
   `Aurena.UI.CollectionContextActionViewModel` and why the copy path stays impossible for retro — is in §12.7
   R4 above.

`Aurena.Workflow.Abstractions` ends at 19 types, naming no domain concept.

---

## 18. Workflow origin — attribution and recovery re-attachment (designed 2026-07-27, ✅ BUILT 2026-07-28)

### 18.1 The problem it solves

A tab that submits a workflow keeps its `WorkflowId` **in memory** and filters the status stream on it. That
works until the app restarts. Recovery re-queues the workflow and it runs again — but the tab that started it
no longer knows the id, so it cannot re-attach, and the work proceeds invisibly except on the Workflows tab.

This is not hypothetical, and it is not one tab's problem:

- **Ripper — ✂ removed from this section's motivation (2026-07-27).** It *looks* like the same gap
  (`RipperPluginViewModel` filters on `status.Id != _ripWorkflowId`, so a recovered rip shows no per-track
  progress), but origin does **not** close it: the per-track bars project onto `_ripTracks`, the submitted rows
  in submit order, which exist only in memory and cannot be rebuilt — the track titles are deliberately absent
  from the persisted node parameters (§12.3's re-derive-rich-inputs rule), and the tab cannot re-read the TOC
  to recover them without assuming a disc the `cd-rip` node itself refuses to assume.
  **§19 dissolves the problem instead of solving it:** a rip that cannot resume after a restart is marked
  `Faulted` at recovery, so there is no recovered rip to re-attach *to* — the row sits on the Workflows tab
  with Retry. Two heavier alternatives (exposing persisted node parameters to consumers; a plugin-side
  rip-in-progress record) were considered and rejected — the first opens parameter-reading as a general engine
  capability, the second creates a second source of truth about one workflow.
- **Albums** — the artwork sweep has the same shape.
- **Scan** — §12.4 makes a scan resumable, so an interrupted scan will resume on next launch and churn the disk
  with nothing on the Scan tab to explain why. Shipping the scan slice without this ships the gap.

### 18.2 The design

A **persisted, opaque origin string** on the workflow, carried through to the status stream:

- `string? Origin` on `WorkflowDefinition`, beside `Kind` (which is already display-only).
- A column on `Wf_Workflow` + a migration — the `AddWorkflowFinishedAt` shape exactly. Existing rows backfill to
  **null, meaning "unknown origin"**, which is a legitimate value here rather than a stranded one (unlike a null
  `FinishedAtUtc`, which made a record invisible to both history and retention).
- The field on `WorkflowStatusSnapshot`, so it rides the live stream, `GetFinishedAsync`, and recovery's
  re-emission alike.

**Re-attachment then needs no new engine query.** Recovered workflows re-emit their status at boot (§11), so a
tab that matches on `Origin` adopts its own recovered work through the subscription it already has.

**The value is the submitting tab's `MediaPluginViewModel.PluginName`** — "Albums", "Scan", "Ripper". That
vocabulary already exists and is already used cross-assembly (tab ordering via `Shell:PluginTabOrder`,
`IMediaScanConsumer.PluginName`), so this introduces no new naming scheme.

### 18.3 Guardrails

- **Attribution metadata only — never an admission, routing or scheduling input.** The moment the scheduler
  reads `Origin`, the engine has started caring who submitted something, and policy has leaked into mechanism
  (§3, §6). It exists to be *displayed* and *matched by the submitter*, nothing else.
- **A free string, like `Kind` — not an enum in the abstractions.** An enum of tab names is the central-`enum`
  shape rejected for node names (§12.4's discovery note / `workflow-engine.md`), for identical reasons: it
  centralises what plugins own, names plugin concepts in the shared layer, and is closed to extension.
- **Origin is identity, not authority.** It answers "is this mine to display and re-attach to". It does **not**
  answer "is it safe to act on this from here" — that is a property of the workflow's *shape*. See §12.4's
  precondition 1, where the cancel gate stays `NodeNames.Length == 1` precisely because a future multi-node
  workflow submitted *from* the Albums tab would pass an origin check and still be unsafe to cancel from there.

### 18.4 To settle — SETTLED while building (2026-07-28)

- **Subscription timing — the re-emission is *not* reliable, and a catch-up query is the answer.** Checked
  against `StartupOrchestrator`: hosted services are started (and `BackgroundService.StartAsync` returns the
  moment `RecoverAsync` hits its first await, so recovery then runs *concurrently*) and only afterwards is the
  main window shown — which is when tab ViewModels are first resolved. So a recovered workflow's boot status
  lands before any tab exists to hear it, non-deterministically. Resolving the tab ViewModels earlier was
  rejected: it would construct every plugin tab before the services they depend on have started, to fix a
  timing problem that a query settles outright. **Built: `IWorkflowEngine.GetActiveAsync()`**, the symmetric
  partner to `GetFinishedAsync` — the in-flight workflows as the same snapshots the live stream carries — which
  a re-attaching tab reads once on activation.
- **Display: store only** (Damien, 2026-07-28). Origin is not shown on the Workflows tab row; it exists to be
  matched by the submitter. Displaying it stays available for free if it is ever wanted.

### 18.5 Sequencing

Its own slice, landing **before** §12.4's scan work, which is the consumer that would otherwise ship the gap.
~~It pays for itself the day it lands by closing the Ripper gap~~ — **that justification expired when §19
landed**, which dissolved the Ripper gap rather than closing it (§18.1). What it pays for now is the Album tab's
adoption fix (below) and, next, the Scan tab.

### 18.6 As built (2026-07-28)

- **`string? Origin` on `WorkflowDefinition`** (last, defaulted, so no existing submitter changed), on
  `WorkflowRecord`, and on `WorkflowStatusSnapshot` beside `Kind`. Migration `AddWorkflowOrigin` — one nullable
  TEXT column, **no backfill and no index**: null legitimately means "unknown origin", and nothing queries by it.
- **Every emission path carries it**: submission, the executor's per-node snapshots, the scheduler's
  cancel-while-queued, recovery's re-queue *and* its §19 fault, retry, and `GetFinishedAsync`'s history.
- **`GetActiveAsync()`** returns in-flight workflows as `Queued` snapshots regardless of their live state — the
  persisted row cannot say how far into its current node the executor is, and progress is advisory and
  re-derived anyway (§7); the run's next tick corrects it.
- **One consumer, and it is the Album tab.** It submits its sweep with `Origin = PluginName` and its projection
  now asks two separate questions: *is it mine* (origin — the thing that survives a restart) and *is the artwork
  node the one running* (`NodeNames[CurrentNodeIndex]`). The second is **§12.4's precondition 1**, landing here
  because the origin rewrite touched the same three lines: the old `NodeNames.Contains(artwork-scan)` filter
  would have had the Album tab adopt the whole library scan and let its Cancel abort it. Terminal statuses are
  still judged on the tracked id alone, because a completed workflow reports an index past its last node.
- **Deliberately still unattributed:** rip, export, relocate and write-tags submit with a null origin. Nothing
  reads their attribution, and inventing it now would be a field with no consumer (the Workflows tab is
  store-only). They cost one argument each whenever a submitter wants re-attachment.
- **Known narrow race, accepted and commented:** a sweep that finishes between `GetActiveAsync` and the tab
  applying its result leaves the affordance lit until the next sweep's terminal status clears it. The
  alternative — no catch-up — fails every time instead of rarely.
- **Tests:** `WorkflowOriginTests` (origin rides every snapshot, survives recovery and history, `GetActiveAsync`
  returns in-flight only) and `ArtworkSweepProjectionTests` over a real `AlbumsPluginViewModel`, written
  red-first: another tab's workflow containing the artwork node is ignored, our own workflow *not at* the
  artwork node is ignored, a recovered sweep is adopted from the catch-up query and Cancel then acts on it.

---

## 19. Crash-resume policy — nodes that must not resume after a restart (designed 2026-07-27, ✅ BUILT 2026-07-28)

### 19.1 The finding

**§12.3 already specified this and the implementation dropped it.** It reads: "A crash mid-rip can't resume
(disc gone) → recovery **rolls back** the partial folder + placeholder entry and marks it `Failed`; the user
re-rips." What was built is `WorkflowRecoveryService` re-queueing **every** `Pending`/`Running` workflow
unconditionally.

So today, if the app dies with the disc still in the drive — the common case, since nobody ejects during a
crash — the rip is re-queued on next launch and **the drive spins up unbidden**. The `cd-rip` node's TOC
re-read protects correctness (a swapped disc or an empty drive faults), but not the surprise.

### 19.2 The decision: node-level, not workflow-level

A `Resumable` flag on `WorkflowDefinition` was the first instinct (Damien, 2026-07-27) and was **rejected as too
coarse**. The rip chain is `album-db-store → cd-rip → encode → write-tags → album-finalise`, and **only
`cd-rip` needs the disc**. A crash during `encode` has every track already ripped to scratch WAVs and needs no
CD at all — a workflow-level flag would discard a rip that was 90% done and had only transcoding left.

Node-level asks the right question, because recovery resumes at `CurrentNodeIndex`: *can the node we would
resume **into** survive a restart?* `cd-rip` no; `encode` yes.

It also resists drift. A per-submission flag rots — a second submit site forgets it or copies it wrongly —
whereas resumability is intrinsic to what the node *does*. Declared beside the node, it cannot be got wrong per
caller. Same reasoning as `NodeIdentity` (§7): declare once, discover it, nothing to keep in sync.

**Marked today: `cd-rip`, and only `cd-rip`.** Every other node re-derives from durable state — files on disk,
DB rows, a pool to walk — and resumes correctly by design.

### 19.3 Mechanism

A **type-level marker on the node**, read at discovery and stored in the registry beside the display:

- A marker interface on the node type, **not** a flag on `NodeIdentity` — identity stays identity, and
  discovery can test the type without constructing the node (which carries DI collaborators).
- `WorkflowNodeDiscovery` records it; the registry exposes it next to `TryGetDisplay`.
- Recovery, per in-flight workflow: resolve the node at `CurrentNodeIndex`; if it is marked, take the terminal
  path below instead of enqueueing.

**Timing: at recovery, before enqueueing** — not on the node's next `StartAsync`. Nothing is admitted, nothing
opens the drive. That is the entire point.

**Outcome: `Faulted`, not `Failed`.** `Failed` is retryable, so the executor would retry straight back into the
same wall. `Faulted` is terminal-needs-intervention, and a Faulted row already offers **Retry**, which resumes
at that node — exactly the affordance wanted: reinsert the disc, press Retry, it picks up where it stopped. The
message names the cause.

### 19.4 Rollback scope — only the in-flight node (correcting §12.3)

`CurrentNodeIndex` advances only on success, so it points at the *unfinished* node; everything before it
genuinely completed. §12.3 assumed the unwind cascades back through those — **that is now wrong**, because it
was written before per-row Retry existed.

Retry resumes *at the faulted node*. If recovery had cascaded, Retry would restart `cd-rip` with the album row,
folder and track rows that `album-db-store` established all deleted underneath it: `encode` would write into a
directory that no longer exists and `write-tags` would find no rows. So **roll back the in-flight node only** —
`CdRipNode.RollbackAsync` removes its partial scratch WAVs, and everything the completed nodes established
stays where the retry needs it.

**The cost is bounded and self-healing.** A user who never retries (scratched disc, changed their mind) leaves
a trackless album row and an empty folder. That is precisely the state `AlbumDbStoreNode.RollbackAsync`'s
"only if still track-less" guard is designed to be safe about, and the next library scan prunes it — an album
left with no tracks is removed entirely by the orphan pass (§13).

**Open follow-up (deliberately not folded in):** `Delete` on a faulted row unwinds nothing today; it removes the
record only. Deleting a faulted rip is arguably the moment the cascade *is* wanted, since the user is saying
"forget this". Left as its own decision rather than smuggled into this slice.

### 19.5 Size and sequencing

Small and independent: a marker interface, a registry field, one branch in recovery, and rollbacks that already
exist. **Sequence it first** of the three designed-not-built slices — it stands alone, and it removes the
Ripper half of §18's motivation (see §18.1), which makes that slice smaller in turn.

### 19.6 As built (2026-07-28)

Landed exactly as designed, no deviations:

- **`INonResumableAfterRestart`** — an empty marker interface in `Aurena.Workflow.Abstractions`. `CdRipNode`
  implements it; nothing else does.
- **`WorkflowNodeDiscovery`** tests `typeof(INonResumableAfterRestart).IsAssignableFrom(nodeType)` and passes
  the answer to `WorkflowNodeRegistry.Register(…, resumesAfterRestart, factory)`, which stores it beside the
  display and answers `ResumesAfterRestart(logicalName)`. That query is on the **internal** registry class only —
  recovery is its one consumer, so the public `IWorkflowNodeRegistry` did not widen. An unregistered name
  answers `true`, leaving the existing "removed plugin → graceful fault at resolve" path untouched.
- **`WorkflowRecoveryService`** now loads the tracked records (`Include(w => w.Nodes)`) instead of an anonymous
  projection — it needs to write to them — and, per workflow, asks the registry about the node at
  `CurrentNodeIndex` before enqueueing. Marked → roll that node back in its own scope (best-effort, logged),
  mark it `Faulted`, `MarkTerminal(Faulted)`, and report a `Faulted` snapshot whose message reads
  *"'Rip CD' cannot resume after a restart — retry it when ready."* The label comes from the node's own
  `WorkflowNodeDisplay`, so the engine still names no domain concept.
- **A `Pending` workflow is faulted too**, not just a `Running` one. It never started a node, but auto-starting
  a queued rip at launch is the same unbidden drive spin-up — and the code needs no special case for it.
- **Tests** (`WorkflowCrashResumePolicyTests`, written red first): faults without running; rolls back only the
  in-flight node and leaves the completed one `Succeeded`; **resumes normally when the workflow has already
  passed its non-resumable node** (the guard against the workflow-level flag rejected in §19.2); faults a
  never-started one; and Retry then runs it to completion from the node it stopped on.
  `WorkflowNodeDiscoveryTests` pins that the marker is read off the type.
