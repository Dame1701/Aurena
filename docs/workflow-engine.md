# The workflow engine

Aurena's workflow engine runs ordered, resource-affecting operations (write tags, move a folder, rip a CD,
encode and export a collection, sweep for artwork) as **persisted, recoverable jobs**, so a multi-step
procedure survives a crash and resumes cleanly. Heavy file work is deferred off the UI: an edit commits its
metadata synchronously and the file consequence runs as a background workflow you watch — and can cancel,
retry or delete — on the **Workflows** tab.

This note documents the system **as built**. For the design rationale, the discarded alternatives, and the
phasing, see [`workflow-engine-plan.md`](workflow-engine-plan.md); section references like "§12.2" point into
that plan.

---

## Assemblies and layering

The dependency direction is strict, and it is what keeps plugins decoupled from the engine:

| Assembly | Contains | References |
|---|---|---|
| **`Aurena.Workflow.Abstractions`** | the neutral contracts: `IWorkflowNode` / `WorkflowNode<TIdentity,TParameters>` / `NodeIdentity` / `WorkflowNodeDisplay`, `IWorkflowNodeParameters`, `IWorkflowNodeRegistry`, `IFileCollectionDescriptor(Provider)`, `WorkflowFileMapping`, `WorkflowOutcome`, `WorkflowResourceKey`, and the **submission surface** `IWorkflowEngine` / `WorkflowDefinition` / `WorkflowNodeDefinition`, plus the two **engine** nodes' parameters (`FileCopyNodeParameters`, `VerifySourcesNodeParameters`) | ~nothing (Core for `WorkflowId`) |
| **`Aurena.Extensibility`** | cross-plugin **contribution contracts only, no behaviour**: `ICollectionExportContributor`, `IAlbumIngestionContributor` — how one plugin asks another for nodes without naming its types (§17.3) | Core, Abstractions |
| **`Aurena.Workflow`** (the engine) | scheduler, executor, recovery, node discovery, persistence (own SQLite context), the hosted service, and the generic `FileCopyNode` / `VerifySourcesNode` | Abstractions, Core, Infrastructure |
| **plugins** (e.g. `Album.Plugin`) | domain nodes + their `internal` parameter types + descriptors + the code that submits workflows | `Aurena.Workflow.Abstractions` (+ `Aurena.Extensibility` to contribute) — **never the engine** |

A plugin references **only the abstractions**. It can submit workflows and contribute nodes because the
submission surface and the node base class live there; the engine internals (scheduler, DB, the registry's
population) stay hidden. This is why removing a plugin can never strand the engine.

**`Aurena.Workflow.Abstractions` names no domain concept** — 19 types, none of them an album, subsong or
episode. A plugin node's parameter type stays `internal` beside its node, and a submitter in another assembly
obtains that node as a *built* `WorkflowNodeDefinition` through an `Aurena.Extensibility` contributor rather
than constructing its parameters. This is build-checked by **`AURWF001`**
(`WorkflowNodeParameterLocationAnalyzer`), which flags a plugin node whose parameter type lives in the
abstractions; the engine assembly is exempt, because `file-copy` and `verify-sources` are the two nodes whose
parameters legitimately live there. See `workflow-engine-plan.md` §17.

---

## Core concepts

- **Workflow** — an ordered, **linear** list of nodes built in code and submitted as a unit (`WorkflowDefinition`).
  Each node runs only if the previous one succeeded. There is no branching and no join (§5).
- **Node** — one operation, implementing `IWorkflowNode` (in practice via
  `WorkflowNode<TIdentity, TParameters>`). Resolved at run time by a **logical name** (a string like
  `"file-copy"`) from a registry, never by an assembly-qualified type — so a refactor can't strand a persisted
  workflow, and a removed plugin's node degrades to a graceful fault instead of an `Assembly.Load` crash.
- **Node identity** — a node's logical name plus how it presents on the Workflows tab, declared once in a
  trivial `NodeIdentity` subclass beside the node. The engine **discovers nodes by reflection** from it; there
  is no registration to write (see *Writing a node*).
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
   reconstructed as the recovered workflows are admitted oldest-first. The exception is a workflow stopped
   inside a node that **cannot resume after a restart** — see below.

`WorkflowEngineHostedService` boots the engine: `WorkflowNodeDiscovery` **populates the registry by reflection
first** (so a recovered workflow's node resolves), then recovery runs, then it hands off to the scheduler loop
for the app's lifetime.

**Persistence** is the engine's own SQLite context (`WorkflowEngineContext`, tables `Wf_Workflow` / `Wf_Node`,
migration `InitialWorkflowEngine`) — separate from every plugin and from the kernel, so it can't bloat Core.

### Nodes that must not resume after a restart

Most nodes re-derive from durable state — files on disk, DB rows, a pool to walk — and resume correctly by
design. A few cannot: their work depends on something the restart destroyed. A node says so by implementing the
marker **`INonResumableAfterRestart`** (today `cd-rip` alone, which needs the physical disc):

```csharp
internal sealed class CdRipNode(…) : WorkflowNode<CdRipNodeIdentity, CdRipNodeParameters>, INonResumableAfterRestart
```

Discovery reads the marker **off the type** and records it in the registry, so recovery can ask whether a node
may resume without constructing it. Recovery then, per in-flight workflow, looks at the node at
`CurrentNodeIndex` — the one it would resume *into* — and if that node is marked:

- **nothing is enqueued**, so nothing is admitted and no hardware is touched at launch (the whole point: a rip
  interrupted by a crash must not spin the drive up on next launch);
- **only that node** is rolled back — `CurrentNodeIndex` advances on success alone, so everything before it
  genuinely completed, and Retry resumes *at* that node and needs what they established still in place;
- the workflow is marked **`Faulted`**, not `Failed` — `Failed` is retryable, so the executor would drive
  straight back into the same wall, whereas a Faulted row offers **Retry**, which is exactly the affordance
  wanted: reinsert the disc, press Retry, it picks up where it stopped. The status message names the cause.

The policy is deliberately per **node**, not per workflow: a rip chain interrupted during `encode` has every
track already on disk and needs no disc at all. See `workflow-engine-plan.md` §19.

---

## Writing a node

Write two types beside each other — an **identity** and the **node** — and you are done. There is nothing to
register: the engine finds the node by reflection at boot.

```csharp
internal sealed record WriteTagsNodeParameters(AlbumId AlbumId) : IWorkflowNodeParameters;

/// The node's stable logical name + how its card reads on the Workflows tab.
internal sealed class WriteTagsNodeIdentity() : NodeIdentity(
    "write-tags", new WorkflowNodeDisplay("Write tags", "Write the album's metadata into its audio files", "TagSimple"));

internal sealed class WriteTagsNode(/* injected deps */)
    : WorkflowNode<WriteTagsNodeIdentity, WriteTagsNodeParameters>
{
    public override async Task<WorkflowOutcome> StartAsync(IWorkflowNodeContext context, CancellationToken ct)
    {
        // Re-derive inputs from Parameters.AlbumId (never trust carried state); do the work;
        // report advisory progress via context.ReportProgress(...); return an outcome.
    }
}
```

A submitter names the node as `WriteTagsNode.LogicalName` — a static the base derives from the identity, so
the string is defined in exactly **one** place. The pattern is foolproof by construction: `NodeIdentity` has no
parameterless constructor, and `WorkflowNode<,>` requires an identity, so a node **cannot** exist without a
name, and there is nothing to keep in sync.

**Discovery** (`WorkflowNodeDiscovery`, engine-side) scans the loaded assemblies that reference the
abstractions, and for each concrete `WorkflowNode<,>` builds its identity — a trivial, dependency-free object,
never the node itself, which carries DI collaborators — reading the name and display off it and registering
`name → sp => ActivatorUtilities.CreateInstance(sp, nodeType)` against the executor's per-workflow scope. Only
the string is ever persisted, so a node may move namespace or assembly, or be renamed, and every persisted
workflow still resolves. Two nodes claiming one name is a **boot-time fault**, deliberately.

> A central `enum` of node names was considered and **rejected**: it would re-centralise what the registration
> classes already proved wrong, name plugin domain concepts in the shared layer, be closed to plugins, and be
> worse for persistence (an int is fragile; a name is back to a string). *Naming* a node needs no analyzer —
> the type system already makes it impossible to get wrong. (`AURWF001` enforces a separate rule: where a
> node's parameter type may live.)

The one asymmetry worth knowing: the two **engine** nodes (`file-copy`, `verify-sources`) also expose a public
`…Parameters.NodeName` const, because plugins submit them from across the assembly boundary and cannot reach
the engine's `internal` identity — those identities read that const. Plugin nodes put the literal in their
identity and expose it through `LogicalName`.

Rules that matter:

- **`Start` must be idempotent and self-verifying.** On a retry or crash-recovery it re-runs, so it must inspect
  the world and skip work already done (a file already present-and-verified is skipped, a partial one redone).
  If re-running it at *launch* would act on state the restart destroyed (a disc in the drive, an open device),
  mark the node `INonResumableAfterRestart` as well — idempotence makes a retry safe, not an automatic resume
  welcome (see the recovery section above).
- **Filesystem / external IO directly is fine**; **domain-data mutations go through the owning lane.** A node
  runs off every plugin's bus lane, so it must not write a plugin's DB directly on its own thread — it either
  publishes a command the lane applies, or (as the relocation pointer-flip does) uses an existing
  **version-gated** service call. (See `docs/message-bus.md` for lane ownership.)
- **The node's dependencies come from DI** — whatever it takes in its constructor must be registered by its
  own plugin, since discovery builds it with `ActivatorUtilities` from the workflow's scope. That resolution
  is **lazy**: a missing registration boots clean and only fails when a user finally runs the workflow, so pin
  the wiring with a test rather than trusting the boot log.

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
| **Podcast relocation** (change a feed's media pool) | `PodcastRelocationService` (the feed's "change media pool" action) | `file-copy → podcast-pointer-flip → podcast-cleanup` (cleanup omitted when the feed was never downloaded) | `feedId` | default (64 MiB) |
| **CD rip** | `CdRipSubmissionService` (`AudioTransformation.Plugin`) | `album-db-store → cd-rip → encode → write-tags → album-finalise` | `cd-rip:{device}` | n/a |
| **Collection export** | `CollectionExportService` (`AudioTransformation.Plugin/Export`) | `verify-sources → «producer nodes» → encode`, or `→ file-copy` when keeping the original format | `collection-export:{collectionId}:{dest}` | **0** on the copy path |
| **Library scan** | `ScanHubViewModel` (the Scan tab's Start) | `scan-pool → «post-scan contributions» → analyse-pool-loudness` (today's contribution: `artwork-scan`; each half omitted when no pool asks for it) | `scan` | n/a |
| **Loudness analysis (one collection)** | `AlbumGridItemViewModel` / `RetroCollectionViewModel` (the "Analyse loudness" context-menu entry) | `analyse-scoped-loudness` | `analyse-loudness:{collectionId}` — deliberately **not** the `scan` lane, so a quick one-collection answer runs alongside a long library scan rather than queuing behind it | n/a |
| **Artwork sweep** | `AlbumsPluginViewModel.SubmitArtworkScanAsync` (the tab's "Fetch artwork" button) | `artwork-scan` | `artwork-scan` | n/a |

Only the album chains name a node list up front. The **rip**, **export** and **scan** chains are *assembled from
contributions*: the rip slots its own `cd-rip → encode` pair between the `ClaimNodes` and `CompletionNodes` an
`IAlbumIngestionContributor` hands back, the export inserts whatever producer nodes an
`ICollectionExportContributor` supplies (today: retro's `retro-render`), and the scan appends whatever nodes
each `IPostScanContributor` returns after its `scan-pool` node (today: the album artwork sweep). No submitter
references the contributing plugin or constructs its parameters.

Descriptor keys in use: `"album-relocate"` (relocation, target inside the media pool) and
`"explicit-mappings"` (the degenerate descriptor whose payload *is* the mappings — used by export, so a copy
moves exactly the files the user saw rather than re-deriving them at run time). The **pointer-flip** node commits the DB's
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

A host tab (`Aurena.App/Hosts/Workflows/WorkflowsHubViewModel`) shows the engine's live state. It draws each
workflow as a left-to-right chain of node cards, keeps a database-backed history (`MaxRecent` is a *retention*
limit, not a display one), and offers per-row **cancel / retry / delete** — retry resuming at the faulted node. The engine
publishes an immutable **`WorkflowStatusChangedEvent`** (an `IIntegrationEvent` in
`Aurena.Core/Events/Integration/`) on the bus at every transition and as a throttled progress tick, carrying a
`WorkflowStatusSnapshot` (id, kind, origin, ordered node names, current index, fraction, item counts, message,
status). The tab `SubscribeOnUi`s to it and shows:

- an **Active** list (queued / running) and a **Recently completed** list (terminal workflows, newest-first,
  timestamped — so a fast job leaves a visible trace instead of vanishing);
- top-line **counts** (queued / running / faulted);
- a **node diagram** per row: the workflow drawn as a left-to-right chain of node cards, each labelled from its
  own `NodeIdentity`'s `WorkflowNodeDisplay`, with progress filling the running card and downstream cards faded
  when a failure means they never ran. A node whose plugin was removed still draws, via
  `WorkflowNodeDisplay.Unknown`.

The diagram is a pure projection of the snapshot's node names + current index — no extra engine data. Node
presentation is declared by the node itself, so the host holds no lookup table of stage labels.

**History is the database.** Finished workflows are read back on open via `IWorkflowEngine.GetFinishedAsync`,
so they survive a relaunch, and `MaxRecent` (Settings → Workflows; default 30, clamped 5–500) is a
**retention** limit rather than a display one — a workflow falling off the end is *deleted*, and Clear deletes
too. Anything else and the tab and the table diverge into an invisible pile of records no button can reach.

### A tab that watches its own workflow

The status stream reports **every** workflow, so a tab that projects one onto its own UI (the Album tab's
artwork sweep, the Ripper tab's per-track bars) has to recognise which is its. Two questions, answered
separately:

- **Is it mine?** Match `WorkflowStatusSnapshot.Origin` — the attribution string the submitter set on its
  `WorkflowDefinition`, by convention its own `PluginName`. Unlike the `WorkflowId` the tab holds in memory,
  origin is *persisted*, so it still identifies the workflow after a restart. It is **identity, not authority**:
  it never answers "is this safe to act on from here" (§18.3).
- **Is my node the one running?** Compare `NodeNames[CurrentNodeIndex]`, never `NodeNames.Contains(…)` — a node
  can appear inside a larger workflow someone else submitted, and "contains" would adopt the whole thing.
  Terminal statuses are the exception: a finished workflow reports an index past its last node, so judge those
  on the tracked id instead.

**Re-attaching after a restart** needs one more thing: recovery re-emits a recovered workflow's status while the
host is still starting hosted services — before any tab exists to hear it. So a re-attaching tab calls
**`IWorkflowEngine.GetActiveAsync()`** once when it initialises (the symmetric partner to `GetFinishedAsync`)
and applies those snapshots through the same handler. `AlbumsPluginViewModel.AdoptInFlightArtworkScanAsync` is
the worked example. See `workflow-engine-plan.md` §18.

**Row actions.** Each row offers only what its state allows, bound to `IsVisible` (never a greyed-out button):
**Cancel** while `Queued`/`Running`, **Retry** when `Faulted`, **Delete** once terminal. Retry resumes **at the
faulted node** — the earlier nodes have already done their work — resetting that node onward to `Pending`,
zeroing its attempt count, and keeping its original FIFO place. Both re-check state engine-side, because a
button only describes the row as it was last painted.

---

## Adding a new consumer

To make a new "do X to a collection" operation:

1. **Describe the files.** Implement `IFileCollectionDescriptorProvider` (if you need the copy node) that maps
   the collection's files → their destinations, keyed by a new string. Register it as
   `IFileCollectionDescriptorProvider`. (For an explicit list settled at submit, the engine's
   `"explicit-mappings"` provider already does this.)
2. **Add any domain nodes** the operation needs (e.g. a commit-to-lane node) — a node plus its identity, per
   *Writing a node*. Nothing to register.
3. **Submit** a `WorkflowDefinition` from a code entry point (a service/command), choosing the node order, the
   exclusive key, and any per-node parameters (e.g. the copy threshold).

If the operation needs a node **another plugin owns**, do not construct its parameters (`AURWF001` will stop
you, and it is a boundary leak besides): ask for a contribution through `Aurena.Extensibility` and splice the
built definitions into your chain. If nothing implements the contract, the capability simply isn't there — a
plugin's absence removes functionality, never correctness.

Everything else — persistence, retry, recovery, admission, progress, the tab — is already there.

---

## Encoding

The `encode` node (`AudioTransformation.Plugin`, logical name `"encode"`) transcodes a set of files to an
encoding profile — the shared step for the CD-rip chain and for exporting an existing album, playlist or retro
collection. Its parameters are the source→destination `WorkflowFileMapping`s (each destination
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

`ICollectionExportService` (`AudioTransformation.Plugin/Export`) turns any `TrackCollection` plus the export
dialog's choice into one submitted workflow. It serves every collection type from one implementation, because
`Album`, `PlaylistSnapshot`, `RetroTrackCollection` and `PodcastFeed` all derive from `TrackCollection`.
Export lives wholly in that plugin — service, dialog, view-model and the `ICollectionContextAction` that puts
"Export…" on a collection's context menu — so no plugin, no Export entry.

Three rules make that possible:

- **Paths go through `IMediaPoolService.ResolvePath(track)`**, never `track.FilePath` directly. An album track's
  path is relative to its media pool; `ResolvePath` maps an `IFileTrack` through its pool and passes anything
  else (a podcast's absolute `LocalPath`, an un-downloaded episode's URL) straight through.
- **Everything is computed at submit.** The user exports the collection as they saw it, and both nodes stay
  idempotent. Output names come from the DB entry, numbered by **position in the collection** (not the track's
  own number, which collides across a playlist) — so names are unique by construction.
- **A track whose audio must be *produced* is routed to its contributor.** A retro tune is synthesised
  in-process by the vendored NostalgicPlayer, so GStreamer cannot read the file at all: `RetroExportContributor`
  contributes a `retro-render` node that writes each tune (subsong included) to a scratch WAV, and the encode
  reads those instead. Routing is **per track**, so a playlist mixing ordinary files with a retro tune works;
  a produced track in a collection no contributor claims is dropped and reported as a shortfall rather than fed
  undecodable to the encode. No producer is the normal case — an album, playlist or podcast already has its
  files on disk, and three plugins do not each restate that.

A caller gates on `ExportableTracks`, which is also what feeds the dialog's count, so the filter and the
displayed number cannot disagree. A contributor may also **refuse** an export before submit via
`DescribeExportBlock` — retro does, when a tune has no known length (usually an unconfigured HVSC song-lengths
path), because rendering an arbitrary length produces silently wrong audio the user cannot detect. That is
distinct from an un-downloaded podcast episode, which is legitimately absent and quietly excluded.

`verify-sources` always runs against the **tracks' own files**, never the contributor's source paths: for a
producing collection the encode reads scratch that does not exist at submit, and what is worth checking is that
the originals are still where the library says. `DeleteSourcesAfterEncode` is then *derived* — true exactly
when a producer made the sources — rather than being another thing a submitter can get wrong.

## The artwork sweep

`artwork-scan` (`Album.Plugin/Artwork`) sweeps the library for albums with no stored cover art and fetches it.
Its parameters are **empty** by design: the node re-derives the missing set from the database at run time and
skips any album whose artwork file already exists, which is exactly what makes its `Start` idempotent under
retry and crash-recovery.

It moved into the engine to close a real race (`CODE_REVIEW.md` F1). The Album tab used to own the sweep with
`_ = Task.Run(...)` and a mutable `_artworkCts` written off the bus lane — a TOCTOU on the "already scanning"
check and a cancel that could be lost. Now the tab **submits and observes**: it publishes the workflow
(exclusive on `artwork-scan`, so two sweeps can never overlap), projects `WorkflowStatusChangedEvent` onto its
progress line via `SubscribeOnUi`, and cancels through `IWorkflowEngine.CancelAsync`. The Scan hub's separate
"finalising" strip went with it, along with the two now-dead events (`MediaScanPostProcessProgressEvent`,
`CancelMediaScanPostProcessRequestedEvent`) — the sweep is visible on the Workflows tab like everything else.

The sweep now also runs as the **library scan's follow-on node** (see below), so a scan fetches its own
artwork. It is *contributed*, not chained by the host: `ArtworkPostScanContributor` (`Album.Plugin/Artwork`)
implements `IPostScanContributor` and returns the `artwork-scan` node, so the Scan tab never names artwork.

## The library scan

The Scan tab (`ScanHubViewModel`) no longer drives the walk directly — it **submits and observes** a `Scan
library` workflow: `scan-pool → «post-scan contributions»` (today `artwork-scan`), exclusive on `scan`, with
`Origin "Scan"`. The `scan-pool` node (`Aurena.UI/ScanPoolNode.cs`) wraps the existing `MediaScanCoordinator`
through an extracted `IMediaScanCoordinator` seam: **one node runs the whole selected-pool walk**, preserving
the coordinator's single shared walk and end-of-run orphan prune (per-pool *nodes* were the earlier design in
§12.4; a single node kept the walk/prune model and the existing progress events unchanged). The node re-derives
everything from disk, so its `Start` is idempotent under retry and crash-recovery.

The walk's fine-grained events are untouched: the coordinator still publishes `MediaScanStartedEvent` /
`MediaScanProgressEvent` / `MediaScanItemFoundEvent`, which the Scan tab renders, and the node also bridges the
started/progress pair into node progress so the Workflows tab bar advances too. The aggregated problems the
walk hits — which the node cannot *return* the way the old awaited call did — ride a new `MediaScanCompletedEvent`
to the Scan tab's banner. Admission is **per-key exclusive on `"scan"`** (two scans never overlap); the strict
"scan only when the engine is empty" global barrier of §12.4 was *not* built. Retiring the old
`MediaLibraryScanCompletedEvent → submit artwork` trigger is what makes artwork the scan's follow-on node;
`MediaLibraryScanCompletedEvent` itself stays (the smart-playlist indexer still consumes it).

## Not yet built

- **Export for podcasts** — the service is collection-agnostic and podcast paths already resolve; it needs the
  context-menu entry and `itemNoun: "episode"`. (Albums, playlists and retro collections are wired.)
- **The "pending relocation" busy-lock** (§10) — blocking a second structural edit on an album mid-relocation.
  Exclusive admission + the optimistic version check cover most of it today.
- **`WindowsDiscService`** — the CD-rip plugin has exactly one platform gate; adding Windows is one branch.
- **The per-file interactive view** (§5.1) — the tab acts per *workflow*, not per file.
- Whether the export destination and profile **persist between exports** (§15).

See `workflow-engine-plan.md` for the full roadmap and the reasoning behind these deferrals.
