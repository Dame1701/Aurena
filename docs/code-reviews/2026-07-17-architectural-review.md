# Aurena — Architectural Review

**Date:** 2026-07-17
**Scope:** Cold review of the full first-party codebase (~100k LOC, ~1,010 tests) — structure, cleanliness, architectural patterns, concurrency, and code smells. Conducted without reference to project memory, to give an unbiased read of the code as it stands.

---

## Verdict up front

This is a **genuinely strong codebase — well above the median for a desktop app of this size**, and unusually disciplined for what appears to be a solo project. The infrastructure layer in particular is staff-level work. The weaknesses that exist are almost all *inherent trade-offs of the chosen architecture* rather than sloppiness, and most are consciously managed.

---

## Structure & architecture

**Pattern: modular monolith with a plugin-based vertical-slice architecture.** One host process, one DI container, one SQLite file, plugins discovered at runtime. This is the right shape for the problem (a media player with optional feature modules) and it's executed coherently.

What's done correctly:

- **Vertical slices.** The Album plugin is the tell: `Albums/`, `Artwork/`, `Metadata/`, `MediaScan/`, `Tracks/`, `Search/`, `Data/`, `Engine/` — each a cohesive feature folder with its own `ServiceCollectionExtensions`. Features are organised by *capability*, not by technical layer. This scales well and keeps change locality high.
- **Bounded contexts per module.** Each plugin owns its own `DbContext` (`AlbumContext`, `PlaylistContext`, `JukeboxContext`, …) with its own migrations and EF compiled models, all over one SQLite file. This is a clean DDD-flavoured decomposition — the kernel (`AurenaContext`) owns cross-cutting read models (facets, ratings, play history) and each feature owns its own tables.
- **Explicit boundary discipline.** 442 `internal` classes vs 178 `public` — the `internal`-by-default rule in CLAUDE.md is actually followed, not just documented. That's rare.
- **Event-driven with a real taxonomy.** Domain vs Integration events, command vs notification as an orthogonal axis, deep immutability of payloads. This is thought-through, not cargo-culted.

**The standout: architecture enforced by custom Roslyn analyzers.** `BusEventImmutabilityAnalyzer`, `BusLaneOwnershipAnalyzer`, `UiThreadMarshallingAnalyzer`, `BusSerializationGuardAnalyzer`, `PrefixedGuidIdAnalyzer`. Most teams write architecture rules in a wiki that rots. Here the invariants *fail the build*. This is the single most impressive thing in the repo and it's the reason the discipline is real rather than aspirational.

---

## Concurrency model

The concurrency design is the codebase's strongest technical asset. `MemoryMessageBus` is excellent:

- **Per-subscriber serial dispatch.** Each subscriber gets its own FIFO lane (`SerialDispatcher`) keyed weakly via `ConditionalWeakTable`. A subscriber sees events in publish order, never re-enters its own handlers, and a slow handler only blocks its own lane. Independent subscribers run concurrently. This gives you actor-like per-subscriber serialisation without an actor framework — and it's the right primitive for a bus feeding UI + audio + DB from many threads.
- **On-demand pump.** The drain loop spins up on first enqueue and exits when empty — no parked tasks, bursts cost one `Task.Run`. Correctly guarded: the idle flag flips under the same lock as the emptiness check, so work is never stranded.
- **Compiled delegates** instead of reflection in the hot path.
- **`WriteGatedCache`** is a textbook lazy/thread-safe cache: lock-free volatile read fast-path, `SemaphoreSlim`-gated writers, DI scope per DB access. The comments even explain *why* it's a separate read+write rather than `??=` (to avoid a read-modify-write on the volatile field). That level of care is consistent throughout.
- Sync-over-async is essentially **absent** — the `.Result` grep hits are all domain `.Result` properties, and the one deliberate `GetAwaiter().GetResult()` (in `WriteGatedCache.Get()`) is documented and defensive (`Task.Run` to escape a captured sync context). No `async void`, no empty catches.

This is the part worth holding up in an interview.

---

## Code quality & maintainability

Consistently high, and — notably — **the quality holds outside the infrastructure showpiece.** Plugins are structured the same way, follow the same conventions, and are tested. That consistency is itself a signal of good stewardship.

The comments deserve special mention: they explain *why*, not *what* (the `WriteGatedCache` volatile reasoning, the tracing context-capture across the `Task.Run` thread hop, the WAL/busy_timeout PRAGMA rationale). This is the documentation that survives refactors.

`UnitOfWork<TContext>` / repository-stages-only is applied correctly: repositories stage, the scope owner commits once. Clean transaction boundaries.

---

## The honest weaknesses

None of these are fatal; all are worth naming.

**1. Plugins are a build-time composition system, not a runtime isolation boundary — by design.** `PluginManager` uses `Assembly.LoadFrom` into the *default* `AssemblyLoadContext`, so plugins can't be unloaded, aren't version-isolated, and register into the shared container with the raw `ServiceCollection`. An earlier draft of this review flagged that as a weakness; it isn't, because it measures the design against a goal Aurena explicitly does not have.

The intent of the plugin system is **configurable opt-out feature bundles**, not third-party extensibility:
- Aurena is a single, complete application. All plugins are first-party, built together, and version-locked to the release — there is never a mixed-version or independently-shipped plugin, so unloadability and per-plugin dependency isolation solve problems that cannot arise.
- The point of the seam is that a user (eventually) composes their own bundle by *omitting* plugins. Drop the retro plugin and Aurena behaves as if retro never existed — every hook gone.
- Third-party plugins are not a goal. Once the source is public, users are encouraged to author plugins, but those are accepted only via review into the Aurena codebase. The engine technically allows a user to sideload their own, but given the application's scope and userbase that path is a non-concern, not a boundary to harden.

So the real quality bar for this system is not isolation but **clean disappearance** — and the code enforces that structurally, not by discipline:

- **Zero inter-plugin references.** Every plugin `.csproj` references only `Aurena.Plugins.Abstractions` (plus Core/UI); no plugin references another. Removal therefore cannot leave a dangling compile-time reference, because none exists. Cross-plugin communication is entirely through the message bus + `Aurena.Core` contracts, which are absence-tolerant (no subscriber ⇒ the event falls on the floor).
- **The host contributes via optional/collection injection, never direct resolution.** No host code resolves a plugin-specific service. Instead the host defines empty extension points that plugins fill: `IEnumerable<IShellOverlay>` (no plugin ⇒ empty list ⇒ nothing renders) and `IShellSystemMenu? = null` (kiosk plugin absent ⇒ null ⇒ the trigger and menu vanish). Absence degrades to *empty collection / null / no subscriber* at every seam, so a missing plugin can't leave a hook behind.
- The kiosk case that *looks* like host→plugin coupling isn't: `IsKiosk` lives in `AppEnvironment`, driven by the launch arg / `AURENA_KIOSK=1`, independent of whether the kiosk plugin is loaded; the plugin only supplies the menu content through the nullable seam. (Every plugin combination has also been manually verified to compose and remove cleanly.)

**One deliberate exception:** `AboutWindow.axaml` hardcodes the NostalgicPlayer / retro credit text, so removing the retro plugin still leaves that attribution in the About box. This is intentional and settled, not a leak: the credits attribute work donated to **Aurena as a whole**, and a contributor whose code was kindly given deserves credit whether or not it appears in a particular build configuration. The "as if it never existed" property applies to *functional* hooks (services, views, events, DI seams), not to acknowledgement of authorship.

**2. No cross-context transactionality.** Each plugin context has its own `UnitOfWork`. A logical operation that spans resources — `AlbumSaveCoordinator` writes sidecar files, moves folders on disk, commits to `AlbumContext`, *then* writes the Lucene index — has **no atomic boundary across those four resources**. It's carefully staged (optimistic-version conflict gate, folder move before DB, index after commit), and partial failures are handled at several points, but states like "files moved + DB committed + Lucene write failed" are reachable and leave search stale. This is inherent to multi-resource work without a coordinator; it's managed about as well as one can without a saga/outbox, but it's the area most likely to bite.

**3. Single-writer SQLite is a scaling ceiling.** WAL gives concurrent readers, but there's still exactly one writer. Concurrent write-heavy workloads (a library scan + a CD rip + play-history recording) serialise at the file behind `busy_timeout=5000`. Mitigated and probably fine for a desktop single-user app, but it's a real ceiling and `SQLITE_BUSY` under contention is a latent failure mode.

> **Clarification (2026-08-05): this concern is about *runtime* concurrent writes, not schema migrations.** Migrations are the one phase where write contention is structurally impossible. Each module contributes a *deferred* migrator to DI via `AddDatabaseMigrator<TContext>` (nothing runs at DLL/registration time); `SchemaMigrationInitializer` then resolves them all and runs them in a single awaited `foreach` — strictly serial, one migrator at a time, on one thread. It's registered as the **first** hosted service and marked `ICriticalStartupService`, so the app doesn't open until it completes and no other writer (UI, scan, rip, play-history recorder) exists during that window. So if this item is ever read as "migrations can contend on the file at startup," that's a misread of the surface — the contention risk lives purely in runtime feature writes above. (Ordering invariant it rests on: the kernel `AddAurenaData()` is registered before any plugin, keeping `SchemaMigrationInitializer` ahead of every plugin's data-work hosted service.)

**4. A couple of methods/classes are growing.** `AlbumSaveCoordinator.ExecuteAsync` is ~150 lines orchestrating metadata writes, folder moves, DB commit, and search re-indexing in one procedural flow — readable today, but it's the kind of coordinator that accretes. `SkinService` (978 lines) and `RoutingMediaPlayerEngine` (677) are doing a lot; `SkinService` in particular bundles manifest parsing, font registration, texture/brush application, *and* file-watch live-reload — a natural split candidate. Minor primitive-obsession too (`EditIndex` as a string re-parsed with `int.TryParse` in multiple places).

**5. Bus swallows handler exceptions into logs.** By design (in-proc, no dead-letter/retry) and reasonable — but a throwing handler is invisible except in logs, with no backpressure or poison-message handling. A known trade-off worth keeping in view.

**6. Vendored forks — two kinds, with different risk profiles.** The "standing liability" framing an earlier draft applied wholesale is only right for one of these categories, because the maintenance/patch-lag cost assumes a *moving upstream*. That assumption holds for the UI vendoring and fails for the retro vendoring.

- **UI forks — the live one to watch.** The Avalonia `ItemsRepeater` fork and the vendored IconPacks tree track *actively developed* upstreams. Here the patch-lag concern is real: bug and (for Avalonia) security fixes don't reach the fork automatically, and the further the fork drifts the harder the eventual reconcile. This is the vendoring worth keeping an eye on — ideally with the upstream commit each was forked from recorded, so a future rebase is tractable.

- **Retro forks — largely justified, not debt.** Both are pinned to a *frozen domain*: retro playback targets music files 40+ years old, so the functional target does not move. Specifically:
  - **NostalgicPlayer** is a deliberately *temporary* fork, still linked to its upstream GitHub source so updates can be pulled/merged. It exists only until SID-seeking features land upstream, after which the local versions are removed. It's a managed transient with a live merge path — the only hygiene risk is the "temporary" state quietly becoming permanent, so it's worth a note recording what it's waiting on.
  - **`ZiggyZ80.cs`** (7,900 lines) is a mature, feature-complete Z80 CPU emulator vendored into the AY core — a sound resource optimisation (not hand-rolling a Z80 emulator from scratch) against a fixed, immutable target (the Z80 ISA). "Nobody wants to touch it" is true but irrelevant: a CPU emulator for a frozen ISA is one of the few kinds of code where *done* is a real state. Upstream churn is near-zero; a rare hard merge is an accepted cost. The only live axis is .NET upgrades, which is a repo-wide concern already handled centrally.

  Net: the retro vendoring is a deliberate, well-reasoned trade-off, not a liability. The residual items are small and self-aware — track the NostalgicPlayer transient so it doesn't ossify, and record fork points for the UI forks.

**7. Documentation sprawl.** 28 docs including both `message-bus.md` *and* `message-bus-deep-dive.md`, plus multiple planning docs. Excellent that it exists; watch for drift where two docs describe the same subsystem.

---

## Overall

**Structurally: excellent.** The module boundaries, event taxonomy, and — above all — the build-time enforcement of architectural invariants put this in the top tier of codebases at this scale.

**Clean & maintainable: yes**, and consistently so across host, infra, and plugins. The comments-explaining-why culture is a genuine multiplier.

**Patterns used correctly: yes** — modular monolith, vertical slices, per-module bounded contexts, unit-of-work, message bus with serial lanes, domain/integration events. These aren't just present, they're understood.

**Biggest genuine risks**, in order: (1) multi-resource operations without a transactional boundary, (2) single-writer SQLite contention under concurrent scans/rips, (3) accretion in the growing coordinators/services. The first is the one worth investing in — an outbox for the DB→search step would remove the most likely inconsistency. (The plugin model, initially flagged here, is not a risk: it's a build-time composition system correctly targeted at opt-out feature bundles, with clean removal enforced structurally — see item 1 above.)

The recurring theme in the weaknesses is that they're **conscious trade-offs of a first-party modular monolith**, not defects. That's the mark of an architect who chose a shape and executed it deliberately, rather than one who drifted into it. As a hiring signal, it reads as strong senior/staff work — the one story that would get probed hard in a design interview is cross-resource consistency, so have a crisp answer ready for that.
