# The workflow engine

Aurena's workflow engine runs ordered, resource-affecting operations (write tags, move a folder, copy an
album to a destination, and — later — encode) as **persisted, recoverable jobs**, so a multi-step procedure
survives a crash and resumes cleanly. Heavy file work is deferred off the UI: an edit commits its metadata
synchronously and the file consequence runs as a background workflow you can watch on the **Workflows** tab.

This note documents the system **as built**. For the design rationale, the discarded alternatives, and the
phasing, see [`workflow-engine-plan.md`](workflow-engine-plan.md); section references like "§12.2" point into
that plan.

---

## Assemblies and layering

The dependency direction is strict, and it is what keeps plugins decoupled from the engine:

| Assembly | Contains | References |
|---|---|---|
| **`Aurena.Workflow.Abstractions`** | the neutral contracts: `IWorkflowNode` / `WorkflowNode<T>`, `IWorkflowNodeParameters`, `IWorkflowNodeRegistration`, `IFileCollectionDescriptor(Provider)`, `WorkflowFileMapping`, `WorkflowOutcome`, `WorkflowResourceKey`, and the **submission surface** `IWorkflowEngine` / `WorkflowDefinition` / `WorkflowNodeDefinition` / `FileCopyNodeParameters` | ~nothing (Core for `WorkflowId`) |
| **`Aurena.Workflow`** (the engine) | scheduler, executor, recovery, persistence (own SQLite context), the hosted service, and the generic `FileCopyNode` | Abstractions, Core, Infrastructure |
| **plugins** (e.g. `Album.Plugin`) | domain nodes + descriptors + the code that submits workflows | **only `Aurena.Workflow.Abstractions`** (never the engine) |

A plugin references **only the abstractions**. It can submit workflows and contribute nodes because both the
submission surface and the registration contract live there; the engine internals (scheduler, DB) stay hidden.
This is why removing a plugin can never strand the engine.

---

## Core concepts

- **Workflow** — an ordered, **linear** list of nodes built in code and submitted as a unit (`WorkflowDefinition`).
  Each node runs only if the previous one succeeded. There is no branching and no join (§5).
- **Node** — one operation, implementing `IWorkflowNode` (usually via `WorkflowNode<TParameters>`). Resolved at
  run time by a **logical name** (a string like `"file-copy"`) from a registry, never by an assembly-qualified
  type — so a refactor can't strand a persisted workflow, and a removed plugin's node degrades to a graceful
  fault instead of an `Assembly.Load` crash.
- **Node parameters** — a small immutable typed template (`IWorkflowNodeParameters`) carrying only ids / paths /
  primitives. The engine serialises it to JSON opaquely at submission and hands it back at run time; rich inputs
  (the actual file list) are **re-derived at execution**, which is what keeps a node's `Start` idempotent.
- **Outcome** (`WorkflowOutcome`, returned by a node's `StartAsync`): `Succeeded`, `Failed` (retryable),
  `Faulted` (terminal / needs intervention — the retry ceiling), `Cancelled`, `Aborted`.
- **Admission** — a workflow is either **safe-to-overlap** (the default: no key, runs freely under the slot
  limit) or **exclusive** on a `WorkflowResourceKey` (no other workflow naming the same key runs while it is in
  flight). There is no general per-resource lock (§9).

---

## Lifecycle

**Submit → schedule → execute**, all event-driven (no polling):

1. **Submit** (`IWorkflowEngine.SubmitAsync`, implemented by `WorkflowSubmissionService`) — **persist-then-run**:
   the workflow (its logical node names + serialised parameters) is durably written to the DB *before* it is
   queued. A crash before the commit is as if nothing happened; after it, launch recovery picks it up.
2. **Schedule** (`WorkflowScheduler`) — a persisted queue drained by a bounded pool of `N` slots
   (`WorkflowEngineOptions.SlotCount`). All scheduling state (pending queue, running set, held exclusive keys)
   is owned by one serial loop; every change arrives as a message, so admission decisions never race. A free
   slot or a new submission triggers the next admissible workflow (exclusive keys gate; everything else runs).
3. **Execute** (`WorkflowExecutor`) — runs the workflow's nodes in order in its own DI scope, persisting each
   transition. Per node: resolve it from the registry, bind its parameters, run `StartAsync`. On `Failed`,
   retry up to `RetryCeiling` with `RetryBackoff`; at the ceiling (or `Faulted`/`Aborted`) it calls the node's
   `RollbackAsync` and faults the workflow. It resumes from the persisted current-node index, re-running the
   in-flight node's idempotent `Start`.
4. **Recover** (`WorkflowRecoveryService`, once at boot) — rehydrate every workflow still `Pending`/`Running`
   at the last shutdown and re-queue it; the executor re-runs the in-flight node. Held exclusive keys are
   reconstructed as the recovered workflows are admitted oldest-first.

`WorkflowEngineHostedService` boots the engine: it **drains all `IWorkflowNodeRegistration`s into the registry
first** (so a recovered workflow's node resolves), then runs recovery, then hands off to the scheduler loop for
the app's lifetime.

**Persistence** is the engine's own SQLite context (`WorkflowEngineContext`, tables `Wf_Workflow` / `Wf_Node`,
migration `InitialWorkflowEngine`) — separate from every plugin and from the kernel, so it can't bloat Core.

---

## Writing a node

Derive from `WorkflowNode<TParameters>`; the base owns the parameter (de)serialisation.

```csharp
internal sealed record WriteTagsNodeParameters(AlbumId AlbumId) : IWorkflowNodeParameters;

internal sealed class WriteTagsNode(/* injected deps */) : WorkflowNode<WriteTagsNodeParameters>
{
    public const string LogicalName = "write-tags";

    public override async Task<WorkflowOutcome> StartAsync(IWorkflowNodeContext context, CancellationToken ct)
    {
        // Re-derive inputs from Parameters.AlbumId (never trust carried state); do the work;
        // report advisory progress via context.ReportProgress(...); return an outcome.
    }
}
```

Rules that matter:

- **`Start` must be idempotent and self-verifying.** On a retry or crash-recovery it re-runs, so it must inspect
  the world and skip work already done (a file already present-and-verified is skipped, a partial one redone).
- **Filesystem / external IO directly is fine**; **domain-data mutations go through the owning lane.** A node
  runs off every plugin's bus lane, so it must not write a plugin's DB directly on its own thread — it either
  publishes a command the lane applies, or (as the relocation pointer-flip does) uses an existing
  **version-gated** service call. (See `docs/message-bus.md` for lane ownership.)
- **Register the node** by contributing an `IWorkflowNodeRegistration` in DI. The engine drains them at boot:

```csharp
internal sealed class WriteTagsNodeRegistration : IWorkflowNodeRegistration
{
    public void Register(IWorkflowNodeRegistry registry) =>
        registry.Register(WriteTagsNode.LogicalName, sp => new WriteTagsNode(sp.GetRequiredService<...>()));
}
// in the plugin's DI: services.AddSingleton<IWorkflowNodeRegistration, WriteTagsNodeRegistration>();
```

Progress is **advisory** (`WorkflowNodeProgress` — a fraction, item counts, a message). It is never persisted;
it drives the Workflows tab and is re-derived on resume.

---

## The generic file-copy node

`FileCopyNode` (logical name `"file-copy"`, in the engine) is domain-agnostic: it copies a set of
`source → destination` absolute paths and never references a domain type. The file set is supplied by an
**`IFileCollectionDescriptor`**, which a plugin provides through an **`IFileCollectionDescriptorProvider`**
(registered in DI, keyed by a string). The node's parameters name the provider and carry an opaque payload:

```csharp
// FileCopyNodeParameters(DescriptorKey, PayloadJson, ResumableCopyThreshold?)
new FileCopyNodeParameters("album-export", JsonSerializer.Serialize(payload), ResumableCopyThreshold: 0)
```

At run time the copy node finds the provider by key, builds the descriptor from the payload, resolves the
mappings **at execution** (so a rename/export knows its file set only when it runs), and copies each file.

**Idempotency at two granularities:**

- *Between files* — a re-run skips files already present-and-verified at the destination and re-copies only the
  missing ones.
- *Within a file* — see the resumable path below.

**Every file is published by an atomic rename.** The copy always writes to a temporary `<dest>.aurena-part` in
the **same directory** as the final file (so the rename stays within one volume, where it is atomic on every
real filesystem), then `File.Move`s it into place. A half-copied file is therefore never visible as complete.

### Fast vs resumable — and why relocation and export differ

`FileCopyNode` picks its copy strategy per file, by size, against a **threshold**:

```
sourceInfo.Length < threshold  ?  fast whole-file File.Copy  :  resumable streamed copy
threshold = Parameters.ResumableCopyThreshold ?? options.ResumableCopyThreshold   // engine default 64 MiB
```

- **Fast whole-file copy** — `File.Copy` into the `.part`, then the atomic rename. No within-file resume, but
  it's quick and lets the OS use fast-copy / copy-on-write clones on local volumes.
- **Resumable streamed copy** — streams into the `.part` in 1 MiB chunks with an fsync checkpoint every 8 MiB,
  **cancellable every chunk**. On a retry it **resumes from the last byte that still matches the source** — the
  resume point is *verified by comparing bytes, never trusted from the file's length*, and any torn/garbage tail
  is truncated and redone. This is what makes it correct on any real filesystem regardless of that filesystem's
  crash-durability guarantees (fsync semantics vary over SMB/NFS). It reports **byte-level progress**
  (`"track.flac · 45 MB / 120 MB"` + a byte-aware fraction), shown as a live bar on the running node.

The threshold is **per-copy** (`FileCopyNodeParameters.ResumableCopyThreshold`), so different operations choose
different behaviour with the *same node*:

| Operation | Threshold | Result |
|---|---|---|
| **Album relocation** (rename) | *unset* → engine default (**64 MiB**) | typical audio tracks (< 64 MiB) take the **fast** path; only a ≥ 64 MiB file streams. Local, same-pool — fast is preferable. |
| **Copy album to a destination** (export) | **0** | **every** file streams resumably. The destination may be a slow/unreliable network share, so within-file resume matters. |

So relocation and export use the **same `FileCopyNode`**; relocation simply doesn't opt into the `0` threshold.
Making relocation always-resumable later is a one-line change (pass `ResumableCopyThreshold: 0` where it builds
the copy node's parameters). The atomic-publish and between-file skip apply to **both** paths regardless.

> Not applicable to object-storage FUSE mounts (S3-style), which don't support partial writes or atomic rename —
> those need a multipart-upload API, not file copy.

---

## Submitting a workflow

Workflows are **built in code** by the initiating plugin (§13 — there is no visual editor). Build a
`WorkflowDefinition` and hand it to `IWorkflowEngine`:

```csharp
var nodes = ImmutableArray.Create(
    new WorkflowNodeDefinition(WriteTagsNode.LogicalName, new WriteTagsNodeParameters(albumId)),
    new WorkflowNodeDefinition(FileCopyNodeParameters.NodeName, new FileCopyNodeParameters("album-relocate", payload)),
    /* … */);

await engine.SubmitAsync(new WorkflowDefinition(
    kind: $"Relocate — {albumName}",   // the friendly label shown on the tab
    nodes: nodes,
    exclusiveKey: new WorkflowResourceKey(albumId.ToString())));  // omit for safe-to-overlap
```

`Kind` is display-only. The `exclusiveKey`, when set, serialises this workflow against any other naming the same
key.

---

## Current consumers

Each is a code path that builds its node list and submits a workflow.

| Operation | Submitted by | Workflow (nodes) | Exclusive on | Copy threshold |
|---|---|---|---|---|
| **Write tags** | `WriteTagsWorkflow` (editor "Write Tags") | `write-tags` | — (safe-to-overlap) | n/a |
| **Relocation** (album/artist rename) | `AlbumSaveWorkflow` (on save, when the name changed) | `write-tags → file-copy → album-pointer-flip → album-cleanup` | `albumId` | default (64 MiB) |
| **Copy to destination** | `AlbumExportService.CopyAlbumToDestinationAsync` | `file-copy` | `album-export:{albumId}:{dest}` | **0** (always resumable) |
| **CD rip** | `CdRipSubmissionService` (`AudioTransformation.Plugin`) | `album-db-store → cd-rip → encode → write-tags → album-finalise` | `cd-rip:{device}` | n/a |
| **Collection export** | `CollectionExportService` (`Aurena.UI`) | `verify-sources → encode`, or `verify-sources → file-copy` when keeping the original format | `collection-export:{collectionId}:{dest}` | **0** on the copy path |

Descriptor keys in use: `"album-relocate"` (relocation, target inside the media pool), `"album-export"` (export,
mirrors the library structure under an arbitrary destination root). The **pointer-flip** node commits the DB's
new track paths + directory via the existing version-gated `SaveAlbumEditAsync` (the linearisation point); the
**cleanup** node deletes the old folder best-effort. Relocation is a *move* (copy → flip → delete); export is a
plain *copy* (source and DB untouched).

Metadata itself is **not** part of the workflow: an edit's names/tags commit synchronously to the DB before the
workflow is submitted, so the rename shows instantly while the file move runs in the background (§9.1/§12.2).
During relocation the DB name is new but the location pointer still points at the old folder — which matches the
disk until the copy succeeds and the pointer flips — so **playback keeps working throughout**, and a failed copy
leaves the album fully working in place.

---

## Observability — the Workflows tab

A host tab (`Aurena/Hosts/Workflows/WorkflowsHubViewModel`) shows the engine's live state. It draws each
workflow as a left-to-right chain of node cards, keeps a database-backed history (`MaxRecent` is a *retention*
limit, not a display one), and offers per-row **cancel / retry / delete** — retry resuming at the faulted node. The engine
publishes an immutable **`WorkflowStatusChangedEvent`** (an `IIntegrationEvent` in
`Aurena.Core/Events/Integration/`) on the bus at every transition and as a throttled progress tick, carrying a
`WorkflowStatusSnapshot` (id, kind, ordered node names, current index, fraction, item counts, message, status).
The tab `SubscribeOnUi`s to it and shows:

- an **Active** list (queued / running) and a **Recently completed** list (terminal workflows, newest-first,
  capped, timestamped — so a fast job leaves a visible trace instead of vanishing);
- top-line **counts** (queued / running / faulted);
- an **expandable per-node breakdown** on every row: the steps in order with live status (pending / running /
  done / faulted), and a **byte-level progress bar** on the running node.

The per-node breakdown is a pure projection of the snapshot's node names + current index — no extra engine data.
The tab is read-only in V1 (no cancel/retry buttons yet, though cooperative cancel exists in the engine).

---

## Adding a new consumer

To make a new "do X to a collection" operation:

1. **Describe the files.** Implement `IFileCollectionDescriptorProvider` (if you need the copy node) that maps
   the collection's files → their destinations, keyed by a new string. Register it as
   `IFileCollectionDescriptorProvider`.
2. **Add any domain nodes** the operation needs (e.g. a commit-to-lane node), each with an
   `IWorkflowNodeRegistration`.
3. **Submit** a `WorkflowDefinition` from a code entry point (a service/command), choosing the node order, the
   exclusive key, and any per-node parameters (e.g. the copy threshold).

Everything else — persistence, retry, recovery, admission, progress, the tab — is already there.

---

## Encoding

The `encode` node (`AudioTransformation.Plugin`, logical name `"encode"`) transcodes a set of files to an
encoding profile — the shared step for CD-rip (`rip → db-store → encode`) and, later, exporting existing
albums / retro tracks. Its parameters are the source→destination `WorkflowFileMapping`s (each destination
already carrying the profile's extension) + the profile id; it wraps a shared **`IAudioEncoder`** seam
(`GStreamerAudioEncoder`: `filesrc → decodebin → audioconvert → audioresample → <profile encoder> → filesink`,
so it accepts any decodable input and applies the profile's settings). It is idempotent — a completed output
is skipped, and each file is encoded into a temp `.part` then atomically renamed — and reports byte-level
progress like the copy node.

Two consumers submit it today: the **CD-rip** producer chain and **collection export**. The submitter computes
every destination path — including the extension, via `IEncodingProfileService.FileExtensionFor`, which is the
single definition of a profile's output extension and **refuses** a format with no registered descriptor rather
than substituting one (the encoder refuses in the same case instead of falling back to `wavenc`).

`DeleteSourcesAfterEncode` is declared by the submitter, never inferred: **true** for a rip, whose sources are
whole-CD scratch WAVs under the temp directory, and **false** for an export, whose sources *are the user's
library*. The node also requires the file to genuinely live under the temp directory before reclaiming it — an
allowlist, not a "not in a media pool" denylist.

## Collection export

`ICollectionExportService` (`Aurena.UI/Common`) turns any `TrackCollection` plus the export dialog's choice into
one submitted workflow. It serves every collection type from one implementation, because `Album`,
`PlaylistSnapshot`, `RetroTrackCollection` and `PodcastFeed` all derive from `TrackCollection`.

Two rules make that possible:

- **Paths go through `IMediaPoolService.ResolvePath(track)`**, never `track.FilePath` directly. An album track's
  path is relative to its media pool; `ResolvePath` maps an `IFileTrack` through its pool and passes anything
  else (a podcast's absolute `LocalPath`, an un-downloaded episode's URL) straight through.
- **Everything is computed at submit.** The user exports the collection as they saw it, and both nodes stay
  idempotent. Output names come from the DB entry, numbered by **position in the collection** (not the track's
  own number, which collides across a playlist) — so names are unique by construction.

A caller gates on `ExportableTracks`, which is also what feeds the dialog's count, so the filter and the
displayed number cannot disagree.

## Not yet built

- **Export for playlists, podcasts and retro collections** — the service is collection-agnostic, but each type
  needs its context menu wired, and retro needs more than that (see `workflow-engine-plan.md` §12.7).
- **The "pending relocation" busy-lock** (§10) — blocking a second structural edit on an album mid-relocation.
  Exclusive admission + the optimistic version check cover most of it today.
- **Rerouting `Podcast.Plugin`'s own copy/merge** onto the shared copy node.
- **`WindowsDiscService`** — the CD-rip plugin has exactly one platform gate; adding Windows is one branch.
- **Scan** as a workflow consumer, and the per-file interactive view.

See `workflow-engine-plan.md` for the full roadmap and the reasoning behind these deferrals.
