# Aurena — Codebase Knowledge Base

> **Purpose.** A self-contained "brain dump" for an engineer (or an LLM) who needs to implement features, fix
> bugs, or refactor Aurena safely **without** having the whole codebase in context. Every claim ties to a file,
> type, or convention. Diagrams live in [`assets/component-map.md`](assets/component-map.md).
>
> **Provenance.** Built by direct exploration of the repository on 2026-07-27 (branch `feature/AddGitHubMirroring`).
> It synthesises and *reconciles* the in-repo docs (`docs/ARCHITECTURE.md`, `docs/FEATURES.md`,
> `docs/workflow-engine.md`, `docs/message-bus.md`, `docs/playlists.md`), the enforced rules in `CLAUDE.md`,
> and the actual source tree. Where the source has moved on from an older doc, this file states the **current**
> reality and flags the drift (see §12, "Known drift").

---

## Table of contents

1. [High-level overview](#1--high-level-overview)
2. [Tech stack & repo topology](#2--tech-stack--repo-topology)
3. [System architecture](#3--system-architecture)
4. [Startup & composition root](#4--startup--composition-root)
5. [The plugin model](#5--the-plugin-model)
6. [Data layer](#6--data-layer)
7. [Message bus & event taxonomy](#7--message-bus--event-taxonomy)
8. [Audio engine](#8--audio-engine)
9. [Workflow engine](#9--workflow-engine)
10. [Feature-by-feature catalogue](#10--feature-by-feature-catalogue)
11. [Remote / web / Subsonic / assistant](#11--remote--web--subsonic--assistant)
12. [Things you must know before changing code (gotchas)](#12--things-you-must-know-before-changing-code-gotchas)
13. [Technical reference & glossary](#13--technical-reference--glossary)

---

## 1 · High-level overview

**Aurena** is a **local-first, cross-platform desktop music player and library manager for collectors.**
"Own your music. Play it anywhere." It manages a local library (fingerprinting, sidecar metadata, multi-disc,
artwork), plays it through a serious GStreamer engine, and serves it to the rest of the LAN (web UI, Subsonic
API, guest jukebox) — scaling down to a Raspberry Pi 5 hi-fi appliance.

**Target users:** serious listeners / collectors who want library hygiene and format coverage over
streaming-service convenience. **Local-first**: the library never leaves the user's network. **Free but not
open source.**

**The single defining idea:** Aurena is *not* a monolith with a plugin folder — it is a **deliberately thin
micro-kernel host** that discovers and loads independent **feature plugins** at runtime. The host cannot even
name a plugin type at compile time. Almost all user-facing capability lives in plugins.

### Headline features (each is a self-contained plugin or subsystem)

| Feature | Business purpose | Lives in |
|---|---|---|
| **Album library** | The core collection: media-pool scanning, fingerprinting, album grid, search, artwork, multi-disc | `Plugins/Feature/Album.Plugin` |
| **Retro / chiptune** | Play SID / tracker / AY formats as first-class library citizens (HVSC scale ~58k subsongs) | `Plugins/Feature/RetroFormats.Plugin` (+ `Ay/`) |
| **CD ripping & encoding** | Get discs/long files into the library (rip → encode → tag) | `Plugins/Feature/AudioTransformation.Plugin` |
| **Podcasts** | Full podcast client: discovery, RSS, offline downloads | `Plugins/Feature/Podcast.Plugin` |
| **Jukebox** | Party feature: guests queue requests from their phones with cooldowns | `Plugins/Feature/Jukebox.Plugin` |
| **Playlists** | Manual + smart (rule-driven, auto-refreshing) + AI (natural-language) playlists | `Plugins/Core/Playlists.Plugin` |
| **Remote web UI** | Angular app + real-time desktop⇄web sync over SSE | `Plugins/Core/RemoteWeb.Plugin` (+ `Aurena.Web`) |
| **Subsonic API** | Stream to third-party clients (Symfonium, DSub, …) | `Plugins/Core/Subsonic.Plugin` |
| **AI assistant / MCP** | Drive the player conversationally via local Ollama; expose an MCP endpoint | `Plugins/Core/Assistant.Plugin` |
| **Kiosk / appliance** | Raspberry Pi hi-fi mode (Wi-Fi/Bluetooth/audio-output/display controls) | `Plugins/Core/Kiosk.Plugin` |
| **10-band EQ + Auto-EQ** | Manual/preset EQ, or genre-driven auto curves | `Aurena.Audio` + host editors |
| **Skins & theming** | Full user skin packs (`.skin`), light/dark, accent, ornament borders, live-reload | `Aurena.Core/Skins`, `Aurena.App/Skins`, `Aurena.UI/Themes` |
| **Workflow engine** | Persisted, recoverable background jobs (write-tags, relocate, copy/export, rip, encode) | `Aurena.Workflow` (+ `.Abstractions`) |

### How features relate (high level)

- Everything playable funnels through **one routing engine** (`RoutingMediaPlayerEngine`) and **one PCM
  bridge**, so EQ/metering/crossfade apply uniformly whether the source is a FLAC or a SID.
- Everything browsable/streamable (in-app, web, Subsonic, jukebox, playlists) hydrates tracks through **one
  seam**: `ITrackStore.GetHydratedItemAsync`. Track-less collection summaries are cheap and resident; full
  track lists load on demand. This single path is what makes the HVSC-scale retro library tractable.
- Modules **never reference each other**. They coordinate only through (a) shared `Aurena.Core` contracts and
  (b) immutable **integration events** on the in-process message bus.

---

## 2 · Tech stack & repo topology

**Stack:** **.NET 10** (`Directory.Build.props` sets `net10.0`, `Nullable=enable`, `ImplicitUsings=enable`) ·
**Avalonia** + **ReactiveUI** (desktop UI, MVVM) · **EF Core + SQLite** (storage) · **GStreamer** (audio) ·
**Lucene.NET** (search) · **TagLibSharp** (tags) · **Chromaprint / AcoustID / MusicBrainz** (identification) ·
embedded **ASP.NET Core** + **Angular** (remote/web) · **Ollama / Google Gemini** (AI) · **Model Context
Protocol** (assistant control surface).

**Scale:** ~1,600 C# files, ~200 AXAML views, 83 `.csproj` (many are vendored icon packs under `Avalonia/`).

### Project map (the ones that matter)

| Project | Role |
|---|---|
| `Aurena` | **Host / composition root**: Avalonia `App`, startup, `PluginManager`, main-window shell, host tabs (`Hosts/`), core EF migrations, appliance glue. |
| `Aurena.Core` | **Contract layer.** Interfaces, models, events, typed IDs, `AurenaPaths`. Depends on ~nothing. Everything depends on it. |
| `Aurena.Infrastructure` | Concrete cross-cutting infra: EF Core (`AurenaContext`), repositories, `UnitOfWork<T>`, `MemoryMessageBus`, reconciliation, `LuceneTextIndex`, settings persistence. |
| `Aurena.UI` | Shared UI building blocks **and the plugin contract** (`IPluginRegistration`, `MediaPluginViewModel`, `DataTemplates`, editors framework, value converters, `ViewModelBase`). Points only at Core (not Infrastructure). |
| `Aurena.Audio` | GStreamer playback engine, routing, EQ, crossfade, spectrum. |
| `Aurena.Extensibility` | **Cross-plugin contribution contracts only** (no behaviour) — where two plugins must share a contract that isn't a Core primitive. |
| `Aurena.Workflow` / `.Abstractions` | Persisted, recoverable background-job engine + its neutral contracts. |
| `Aurena.CodeGeneration` | Roslyn **source generator** (analyzer-only, `netstandard2.0`) → generates prefixed-GUID typed-ID structs. |
| `Aurena.Testing` | Shared test infra: `EventClassificationAssert`, `SyncBus`, `ImmediateDispatcher`. |
| `Aurena.Remote` / `.Remote.Abstractions` | Remote-control DTO/SSE contracts (the jukebox and remote web build on these). |
| `Aurena.Web` | The **Angular** client source (`ClientApp/`), built into `RemoteWeb.Plugin/wwwroot`. |
| `Aurena.Playlists` (+ `.Tests`) | Legacy/companion playlists code (the live plugin is `Plugins/Core/Playlists.Plugin`). |
| `Avalonia/` | **Vendored** third-party trees: an `ItemsRepeater` fork and the IconPacks.Avalonia packs. Shielded from repo build defaults. |

### Plugin roster (current, on disk)

Plugins are split into **`Plugins/Core/*`** (infra-ish, always-present capabilities) and **`Plugins/Feature/*`**
(user-facing feature modules). Each has a matching `.Tests` project.

- **Core:** `Assistant.Plugin`, `Kiosk.Plugin`, `Playlists.Plugin`, `RemoteWeb.Plugin`, `Subsonic.Plugin`
- **Feature:** `Album.Plugin`, `AudioTransformation.Plugin`, `Jukebox.Plugin`, `Podcast.Plugin`,
  `RetroFormats.Plugin` (with a nested `Ay/Ay.csproj` Z80/AY emulator)

> ⚠️ **Drift note.** `docs/ARCHITECTURE.md` predates a reorganisation: it describes Subsonic, Kiosk and the
> assistant as living *inside the host* and lists plugins at `Plugins/Album.Plugin`. Reality today: they are
> **standalone plugins** under `Plugins/Core|Feature/*`. The bare `Plugins/*.Plugin` folders still on disk are
> stale `bin/obj` leftovers — the real projects are the `Core/` and `Feature/` ones (confirmed by the `.csproj`
> paths). Treat this file as authoritative on layout.

---

## 3 · System architecture

The four load-bearing decisions (from `docs/ARCHITECTURE.md` §1, still true):

1. **One process, one DI container, many modules.** Host + every plugin share a single
   `IServiceCollection`/`IServiceProvider`. Plugins are trusted first-party assemblies — *not* sandboxed. They
   both **consume** host contracts and **contribute** implementations the host resolves polymorphically.
2. **One SQLite file, many `DbContext`s.** Each module owns its context, entities, and migration history, all
   mapping onto the *same* physical DB file. Modules never touch each other's tables.
3. **Decoupling via an in-process message bus**, carrying immutable events classified *domain* (module-private)
   or *integration* (cross-assembly).
4. **`internal` by default.** Visibility is a boundary tool — `public` only when you can name an out-of-assembly
   consumer. This is what keeps the plugin model honest.

See [`assets/component-map.md`](assets/component-map.md) §1 for the dependency diagram. Critical structural
facts:

- **The host references plugins with `ReferenceOutputAssembly="false"`.** The `ProjectReference` only forces
  build order and copies each plugin's output into the host's `Plugins/` dir — **no compile-time link**.
  Discovery is purely reflective at runtime. This is the mechanical fact behind the micro-kernel claim.
- **Plugins never reference each other.** Shared vocabulary sinks into `Aurena.Core` (`TrackCollection`,
  `ITrack`, primitives). Cross-plugin *contribution contracts* live in `Aurena.Extensibility`.
- **`Aurena.UI` does not depend on `Aurena.Infrastructure`** — UI sees only Core contracts, never EF/repos/bus
  implementation.

---

## 4 · Startup & composition root

Startup is **hand-orchestrated**, not `Host.CreateApplicationBuilder`, because a splash screen must appear
*before* the container is built. Sequence (see [`assets/component-map.md`](assets/component-map.md) §2):

**`Program.Main` (`Aurena.App/Program.cs`)** — before Avalonia:
- Bootstrap Serilog → `bootstrap.log` (so pre-container failures survive).
- Platform quirks: pin culture; suppress benign Linux DBus shutdown exception; **on macOS re-exec the process
  once** with `DYLD_FALLBACK_LIBRARY_PATH` set so Homebrew GStreamer dylibs resolve (dyld captures that env var
  at process start, so it must be set before managed code runs).
- Pick an X11 backend (GLX → EGL → software) — matters for the Pi kiosk.

**`App.OnFrameworkInitializationCompleted` (`Aurena.App/App.axaml.cs`)** — early UI-bound steps:
1. Seed a user-editable `appsettings.json` into the data dir on first run; build `IConfiguration` (+ env overrides).
2. Build the configured Serilog logger; retire the bootstrap log.
3. Apply persisted theme/resolution; show `SplashWindow`; do everything else on a background thread.
4. Register **host** services into a fresh `ServiceCollection`: `AddInfrastructure()`, `AddServices(config)`,
   `AddAudioEngine()`, `AddUiServices()`, `AddViewModels()`, `AddEditors()`. (Plugin services are **not** here —
   plugins contribute their own during the scan.) Then construct `StartupOrchestrator` and `await RunAsync()`.

**`StartupOrchestrator.RunAsync` (`Aurena.App/StartupOrchestrator.cs`)** — drives the host through an `IStartupView`
abstraction (so it never touches Avalonia types):
5. `PluginManager.ScanAndRegister` — discover & register plugins into the *same* collection.
6. `collection.BuildServiceProvider()` — the single container for the process, **pinned in an `App` field** for
   the app's lifetime (see §12 GC hazard).
7. Start every `IHostedService` (DB init, reconciliation, remote API, Subsonic, search-index builders, workflow
   engine). **The splash is gated on these** — index build shows real progress; the main window only opens once
   they complete.
8. Eagerly construct the media engine so a native GStreamer failure surfaces here (logged), not later on the UI
   thread.
9. `ShowMainWindowAsync`, fade out the splash.

This ordering is intentional and tightly coupled (theme before splash, config before configured logger, index
handler subscribed before hosted services start). Inline comments in those two files are the canonical rationale.

---

## 5 · The plugin model

A plugin is an assembly in `Plugins/` (its folder name matches its DLL) exposing one `IPluginRegistration`
(`Aurena.UI/IPluginRegistration.cs`):

```csharp
public interface IPluginRegistration
{
    void RegisterServices(IServiceCollection services);
    void RegisterDataTemplates(DataTemplates globalDataTemplates);
}
```

**`PluginManager.ScanAndRegister` (`Aurena.App/Plugins/PluginManager.cs`)** is small and defensive:
- Enumerates each subdirectory, `Assembly.LoadFrom`s the matching DLL.
- Finds the single concrete `IPluginRegistration` via reflection (catching `ReflectionTypeLoadException`, so a
  missing transitive dep logs-and-skips instead of aborting the whole load).
- Calls `RegisterServices` (into the shared collection) and `RegisterDataTemplates` (VM→View mappings into the
  global `DataTemplates`).
- **Any plugin failure is isolated** — logged and skipped; the app still starts.

**Real example** (`Plugins/Feature/Album.Plugin/RegisterPlugin.cs`) — the plugin groups its own registration
extension methods and declares its settings-persistence contracts + DataTemplate mappings:

```csharp
public class RegisterPlugin : IPluginRegistration, IPluginViewRegistration
{
    public void RegisterServices(IServiceCollection services)
    {
        services.AddSettingsPersistence(p => {
            p.Register<AlbumSortChangedEvent>("Album.Plugin", (e, s) => { s["SortMode"] = e.SortMode; ... });
            p.Register<MediaScanSettingsChangedEvent>("Album.Plugin:AcoustId", ...);
        });
        services.AddEngineServices();     // contributes IEngineContributor
        services.AddDataServices();       // AlbumContext + repositories + IUnitOfWork<AlbumContext>
        services.AddTrackServices();      // ITrackSource / ITrackStore
        services.AddMediaScanServices();
        services.AddSearchServices();
        services.AddLibrarySource();      // Subsonic/library integration
        // …
    }
    public void RegisterDataTemplates(DataTemplates t)
    {
        t.RegisterTemplate(typeof(AlbumsPluginViewModel), typeof(AlbumsPluginView));
        t.RegisterTemplate(typeof(TrackListViewModel), typeof(TrackListView));
        // …
    }
}
```

**How a plugin surfaces in the UI:** it registers a `MediaPluginViewModel` subclass
(`Aurena.UI/MediaPluginViewModel.cs`) that the host's `MediaPluginsHostViewModel` shows as a tab. That base
class *is* the host↔plugin UI contract: `Icon`, `FriendlyName`, `SupportsSearch` + `SearchResultsViewModel`,
sort options, scanning, `OwnsCollection(...)` (so a remote-control browse routes into the right tab), and an
`InitialiseAsync` hook driven by ReactiveUI `WhenActivated`.

**Because everything lands in one container**, a plugin can consume host contracts (`IMemoryMessageBus`,
`IMediaPoolService`, `ITrackStore`, `IUnitOfWork<T>`) *and* contribute implementations of host contracts
(`IEngineContributor`, `IMediaScanProvider`, Subsonic integrations, `IHostedService`,
`IWorkflowNodeRegistration`) that the host resolves via `IEnumerable<T>` — **without the host naming the
plugin**. Adding a plugin extends behaviour with **zero host edits** (open/closed seam).

**DI conventions:** long-lived collaborators (engine, bus, services, persistent-UI VMs) are **singletons**;
EF `DbContext`s + their repositories + matching `IUnitOfWork<TContext>` are **scoped** (so a scope shares one
change tracker). Bus-only singletons that only work by subscribing in their constructor (`AutoEqualiserCoordinator`,
etc.) are **eagerly resolved at startup** so they actually come into existence.

**Worked path to add a plugin** (from `docs/ARCHITECTURE.md` §14):
1. New `Plugins/Feature/MyFeature.Plugin` referencing Core/Infra/UI with `Private="false"`.
2. If it stores data: `MyFeatureContext : DbContext` routed through `UseAurenaSqlite("__MyFeatureMigrationsHistory")`,
   `AddUnitOfWork<MyFeatureContext>()`, scoped staging-only repositories, generate a migration.
3. Add `IPluginRegistration` (services + VM→View templates).
4. Surface a `MediaPluginViewModel` subclass (icon, name, search/sort).
5. If it plays audio: contribute an `IEngineContributor` for its extensions.
6. Communicate only via Core contracts + bus events; keep events `internal` (`IDomainEvent`) unless another
   assembly genuinely consumes them.
7. Add `MyFeature.Plugin.Tests` — `EventClassificationAssert` runs automatically.
   **None of this touches the host or any other plugin.**

---

## 6 · Data layer

### One file, many contexts

Each module has its own `DbContext` — `AurenaContext` (core: media-pools/ratings/track-index), `AlbumContext`,
`RetroContext`, `PodcastContext`, `JukeboxContext`, `EncodingProfileContext`, `PlaylistContext`,
`WorkflowEngineContext` — **all pointing at the same SQLite file.**

The shared seam is **`AurenaSqliteOptions.UseAurenaSqlite(...)`** (`Aurena.Infrastructure/Data`): every context
routes connection setup through this one method, which sets the data-source path, applies a connection
interceptor for concurrency PRAGMAs, and gives each context **its own migrations-history table** (e.g.
`__AurenaMigrationsHistory`, `__WorkflowMigrationsHistory`). So contexts coexist without migrations colliding,
and each module migrates independently. **This is the single place a provider swap (e.g. PostgreSQL) would
touch.**

Each context binds a **compiled model** via `UseModel(...Instance)` (the `CompiledModels/` folders) — a
startup perf win that skips runtime model building, guarded by an `EF_TOOLING` symbol so design-time tools
still rebuild when generating migrations. Migrations are added via the repo's `add-migration.sh`.

### Repository + Unit of Work (two hard rules)

- **Repositories stage only.** Write methods `Add`/`Update`/`Remove` against the change tracker but **never call
  `SaveChanges`** (rule in `CLAUDE.md`).
- **The scope owner commits once** via `IUnitOfWork<TContext>` (`Aurena.Infrastructure/Data/UnitOfWork.cs`).
  It's generic over the context, so one implementation serves every module unambiguously — each closed
  `IUnitOfWork<AlbumContext>`, `IUnitOfWork<RetroContext>`, … resolves the *same scoped context instance* its
  repositories use. The caller decides the transaction boundary by calling `SaveChangesAsync` once.

### The hydration seam

`ITrackStore.GetHydratedItemAsync` (`Aurena.Core`) is the single path by which in-app playback, web browse,
Subsonic and jukebox all load full track lists. Collection *summaries* are cheap and resident; *tracks* load on
demand. This is the key to HVSC-scale retro handling.

---

## 7 · Message bus & event taxonomy

`IMemoryMessageBus` (impl `MemoryMessageBus`, `Aurena.Infrastructure`; contract in
`Aurena.Core/MessageBus/IMemoryMessageBus.cs`) is the pub/sub backbone. Deep dive: `docs/message-bus.md`.

```csharp
public interface IMemoryMessageBus
{
    IDisposable Subscribe<T>(Action<T> handler);                    // + named overload for tracing
    IDisposable SubscribeAsync<T>(Func<T, Task> handler);           // bus awaits the returned Task
    void Publish<T>(T e) where T : class;                           // async dispatch, returns immediately
    void PublishSync<T>(T e) where T : class;                       // inline sync handlers (high-freq)
    // (+ PublishTrackChange, which freezes a live collection into a TrackCollectionSnapshot)
}
```

**The load-bearing, compiler-unenforced invariant — per-subscriber serial dispatch:** each subscriber
*instance* gets its own serial FIFO queue. Events are delivered one at a time, in publish order, never
re-entrantly; the next event never starts until the current handler's `Task` completes. Independent subscribers
run concurrently. **Payoff:** a stateful subscriber can read-modify-write **without its own lock**.

- `Publish<T>` enqueues to each lane and returns *before* handlers run — but the work is still tracked and
  serialised (this is **not** `_ = XxxAsync()` fire-and-forget; the bus awaits each handler).
- `PublishSync<T>` runs *sync* handlers inline on the caller (audio callbacks). It **bypasses the queues**, so
  it gives **no ordering guarantee** vs `Publish` — only for subscribers that share no state with `Publish`
  handlers.

### Event taxonomy — two orthogonal axes (enforced at build time)

**Axis 1 — scope.** Every `AppEvent` is exactly one of:
- **`IDomainEvent`** — published *and* consumed within one module. Stays `internal`, in that module's `Events/`
  folder. `internal` *mechanically* stops another module subscribing.
- **`IIntegrationEvent`** — a genuine cross-assembly contract (concrete subscriber in another assembly, or the
  host names the type concretely, or ≥2 modules share it). `public`, in `Aurena.Core/Events/Integration/`.
  **Deeply immutable** — IDs, value-type DTOs, enums, `ImmutableArray<T>` — never a live EF entity.

A module subscribes to **other modules' integration events only, never their domain events** (visibility
enforces this for free).

**Axis 2 — intent** (orthogonal):
- **Command** (`IAppCommand`) — imperative request for *one* owner to *do* something; outcome returns as a
  separate notification. (`IAppCommand`, not `ICommand`, to avoid MVVM's `System.Windows.Input.ICommand`.)
- **Notification** (no marker, default) — a past-tense fact (`…Added`/`…Changed`/`…Completed`).

**Enforcement:** `EventClassificationAssert` (`Aurena.Testing`) runs from **every test project** as a build-time
guard — an unclassified or mis-placed event fails the suite. Immutability of the `TrackCollection` family is
build-checked by the `BusEventImmutabilityAnalyzer` (`AUREVT001`): it forbids a live
`TrackCollection`/`Album`/`Playlist`/`RetroTrackCollection` on any `AppEvent`. A play/collection event that must
carry a whole collection carries an immutable **`TrackCollectionSnapshot`** (see `MediaEngineTrackChangedEvent`,
published via `IMemoryMessageBus.PublishTrackChange`, which freezes the live collection).

### Bus-lane ownership rule (build-checked: `AURBUS001`/`AURBUS002`)

A subscriber's shared state is owned by its serial lane. **Mutate that state only inside the subscriber's own
handlers.** An entry point reached from another thread (UI, remote API, assistant) must **publish an event and
let a handler apply the change** — never touch the state directly (an off-lane write interleaves with an
in-flight handler → torn read / lost update). A method already running *on* the lane mutates directly. Also
guarded: the `message-bus-serialization-guard` skill catches `Task.Run` / `_ = XxxAsync()` / `async void` inside
a bus subscriber that would silently escape the serial guard.

### Reconcile-over-outbox (not a durable outbox)

Aurena deliberately has **no durable outbox/inbox**. Instead: idempotent in-process push + a durable retry queue
(`PendingReconciliation` rows + `ReconciliationProcessor`/`ReconciliationQueue` in
`Aurena.Infrastructure/Reconciliation`, run as a hosted service) + scan-based reconciliation to heal misses.
The integration-event set is kept explicit so a real outbox *could* be bolted on cheaply — but the design
choice is that a single-process local-first app doesn't need one.

---

## 8 · Audio engine

Playback lives in `Aurena.Audio` behind `IMediaPlayerEngine` (`Aurena.Core/Services/`; see
`Aurena.App/MEDIA_ENGINE.md`). The registered engine is **`RoutingMediaPlayerEngine`** — a **composite/strategy**
that owns no codec. See [`assets/component-map.md`](assets/component-map.md) §3.

- **Per-format engines via `IEngineContributor`.** Each playback-capable plugin contributes an
  `IEngineContributor` declaring the extensions it handles + a factory for an engine that plays them
  (`AlbumEngineContributor`, `RetroMediaPlayerEngineContributor`). The router injects
  `IEnumerable<IEngineContributor>`, flattens to an extension→factory dict, and dispatches `Load(track)` by
  extension. **New playable format = ship a plugin with one more contributor**; router untouched.
- **GStreamer + a PCM bridge.** The audio path runs through `GStreamerRuntime` and `GStreamerPcmBridge` (built
  by `GStreamerPcmBridgeFactory` at 44.1 kHz/stereo). The bridge is where the 10-band EQ
  (`GStreamerEqualizerController`), spectrum (`GStreamerSpectrumProcessor`) and PCM tapping happen —
  chiptune/tracker engines *render PCM* and feed the same bridge, so EQ/metering/crossfade apply uniformly.
- **Crossfade/gapless** — `CrossfadeOrchestrator`; the router preloads the next track and runs a position timer
  to fire fades at the configured threshold (default 3 s).
- **Auto-EQ** — `AutoEqualiserCoordinator` (`Aurena.Audio/AutoEqualiserCoordinator.cs`) listens on the bus for the playing collection's genres and resolves a
  curve. It's a bus-driven singleton that must be **eagerly activated** (§5). Genre→curve mapping uses a curated
  preset catalogue with a large alias table; blend strategies pick best/top-2/all when a track spans genres.
- **Output-device routing** (kiosk) is plumbed through `AudioOutputDeviceChangedEvent`.

---

## 9 · Workflow engine

Runs ordered, resource-affecting operations as **persisted, recoverable jobs** so a multi-step procedure
survives a crash and resumes cleanly. Full as-built doc: `docs/workflow-engine.md`; rationale/roadmap:
`docs/workflow-engine-plan.md`. Lifecycle diagram: [`assets/component-map.md`](assets/component-map.md) §5.

**Strict layering (what keeps plugins decoupled from the engine):**

| Assembly | Contains | References |
|---|---|---|
| `Aurena.Workflow.Abstractions` | neutral contracts: `IWorkflowNode`/`WorkflowNode<T>`, `IWorkflowNodeParameters`, `IWorkflowNodeRegistration`, `IFileCollectionDescriptor(Provider)`, `WorkflowFileMapping`, `WorkflowOutcome`, `WorkflowResourceKey`, and the submission surface `IWorkflowEngine`/`WorkflowDefinition`/`WorkflowNodeDefinition`/`FileCopyNodeParameters` | ~nothing (Core for `WorkflowId`) |
| `Aurena.Workflow` (engine) | scheduler, executor, recovery, own SQLite context, hosted service, the generic `FileCopyNode` | Abstractions, Core, Infrastructure |
| **plugins** | domain nodes + descriptors + the submitting code | **only `Aurena.Workflow.Abstractions`** (never the engine) |

**Core concepts:**
- **Workflow** — an ordered, **linear** list of nodes (no branching/join). Each runs only if the previous
  succeeded.
- **Node** — one operation, resolved at run time by a **logical name** string (e.g. `"file-copy"`) from a
  registry, never by assembly-qualified type. A refactor can't strand a persisted workflow; a removed plugin's
  node degrades to a graceful fault instead of an `Assembly.Load` crash.
- **Node parameters** — small immutable typed template (ids/paths/primitives). Serialised opaquely to JSON at
  submit; rich inputs (the file list) are **re-derived at execution** → keeps `Start` idempotent.
- **Outcome** — `Succeeded` / `Failed` (retryable) / `Faulted` (terminal, hits retry ceiling) / `Cancelled` /
  `Aborted`.
- **Admission** — **safe-to-overlap** (default) or **exclusive** on a `WorkflowResourceKey`.

**Lifecycle (event-driven, no polling):** Submit (`WorkflowSubmissionService`, **persist-then-run**) → Schedule
(`WorkflowScheduler`, bounded slot pool, one serial loop owns all scheduling state) → Execute
(`WorkflowExecutor`, own DI scope, per-node retry w/ backoff, `RollbackAsync` at ceiling, resumes from persisted
node index) → Recover (`WorkflowRecoveryService` once at boot re-queues everything `Pending`/`Running`).
`WorkflowEngineHostedService` drains all `IWorkflowNodeRegistration`s into the registry first, then recovers,
then runs the scheduler loop. Persistence = `WorkflowEngineContext` (tables `Wf_Workflow`/`Wf_Node`).

**Writing a node:** derive `WorkflowNode<TParameters>`; `Start` must be **idempotent & self-verifying**
(re-inspect the world, skip done work); **filesystem IO direct is fine, but domain-DB mutations go through the
owning lane** (publish a command or use a version-gated service call — a node runs off every plugin's bus lane).
Register via `IWorkflowNodeRegistration` in DI.

**The generic `FileCopyNode`** (logical `"file-copy"`, in the engine) is domain-agnostic: copies
`source→destination` absolute paths, file set supplied by an `IFileCollectionDescriptor` from a plugin's
`IFileCollectionDescriptorProvider` (keyed by string). Idempotent between files (skip present-and-verified) and
within a file (resumable streamed copy). **Every file is published by an atomic rename** (`<dest>.aurena-part`
in the same dir → `File.Move`). Copy strategy chosen per-file by size vs a threshold (default 64 MiB): fast
whole-file `File.Copy` below, resumable 1 MiB-chunk streamed copy (fsync every 8 MiB, byte-verified resume)
above. Threshold is **per-copy** — relocation uses the default (local, fast); export passes `0` (always
resumable, because the destination may be a slow network share).

**Current consumers** (each builds a node list and submits): write-tags, album relocation
(`write-tags→file-copy→album-pointer-flip→album-cleanup`, exclusive on `albumId`), copy-to-destination export,
CD rip (`album-db-store→cd-rip→encode→write-tags→album-finalise`), collection export
(`verify-sources→encode` or `→file-copy`). Metadata itself is **not** in the workflow — an edit commits
names/tags synchronously *before* submit, so the rename shows instantly while the file move runs in the
background, and playback keeps working throughout (the location pointer flips only after the copy succeeds).

**Observability:** the **Workflows** host tab (`Aurena.App/Hosts/Workflows/WorkflowsHubViewModel`) `SubscribeOnUi`s
to the immutable `WorkflowStatusChangedEvent` (an integration event carrying a `WorkflowStatusSnapshot`) and
draws each workflow as a chain of node cards with byte-level progress on the running node, plus per-row
cancel/retry/delete.

---

## 10 · Feature-by-feature catalogue

Each entry: **business need → how it works technically → cross-feature interactions → edge cases.**

### 10.1 Album library (`Plugins/Feature/Album.Plugin`)
- **Need:** the primary collection — multi-root, multi-disc, big, format-obsessed.
- **Tech:** `AlbumContext` (own EF context). **Media Pools** (multiple roots, default sorts first) via
  `IMediaPoolService`. **Background incremental scanning** contributes an `IMediaScanProvider`; live scan status.
  **Album grid/list** VMs (`AlbumsPluginViewModel`), track lists (`TrackListViewModel`), Lucene search
  (`SearchServices` → `SearchResultsViewModel`). **Fingerprinting/metadata:** Chromaprint (`fpcalc`) → AcoustID
  → MusicBrainz with confidence scoring (`MediaScanSettings`, AcoustID API key in settings). **Sidecar
  metadata** survives tag rewrites; dedicated track/album editors; **tag write-back** workflow. Album **tools:**
  merge (`Tools/MergeAlbum`), duration-fix (`Tools/DurationFix`), reveal-in-file-manager. **Relocation & export**
  via the workflow engine (§9).
- **Interactions:** contributes `AlbumEngineContributor` (playback), a Subsonic library integration
  (`Integrations/Library`), workflow nodes (`WriteTagsNode`, album relocation/cleanup). Publishes/consumes bus
  events (`AlbumSortChangedEvent`, `MediaScanSettingsChangedEvent` — persisted via `AddSettingsPersistence`).
- **Edge cases:** paths are **relative to the media pool** — always resolve via `IMediaPoolService.ResolvePath`,
  never `track.FilePath`. Fingerprinting requires `fpcalc` on PATH.

### 10.2 Retro / chiptune (`Plugins/Feature/RetroFormats.Plugin`, `Ay/`)
- **Need:** play SID/tracker/AY formats as first-class citizens at HVSC scale (~58k subsongs).
- **Tech:** `RetroContext`; its **own Lucene search** and **on-demand collection hydration** (see
  `docs/retro-search-plan.md`, `docs/retro-virtualization-plan.md`). Three independent emulation stacks: **SID**
  (cycle-accurate, HVSC/STIL aware — `.sid/.c64/.mus/.str/.prg`), **NostalgicPlayer** trackers (MOD/XM/IT/S3M +
  libxmp family, AHX/THX/HVL, TFMX — vendored, see `nostalgicplayer-source-vendored` memory), and **AY-3-8910**
  (`.ay` via a bundled **Z80 CPU emulator** — the nested `Ay/Ay.csproj`).
- **Interactions:** contributes `RetroMediaPlayerEngineContributor` (renders PCM into the shared bridge);
  supports playlists (mixed-source). A `retro-render` workflow node exists.
- **Edge cases:** subsong-level addressing; summaries resident, tracks hydrated on demand — do not eagerly load
  58k rows.

### 10.3 CD ripping & encoding (`Plugins/Feature/AudioTransformation.Plugin`)
- **Need:** get discs and long recordings into the library cleanly.
- **Tech:** MusicBrainz **disc-ID lookup** → CD-Paranoia rip pipeline → **encode** node → tag. **Encoding
  profiles** (`EncodingProfileContext`) for FLAC/MP3/AAC/OGG; `IEncodingProfileService.FileExtensionFor` is the
  single definition of a profile's output extension (refuses a format with no descriptor). The `encode` node
  wraps `IAudioEncoder` (`GStreamerAudioEncoder`: `filesrc→decodebin→audioconvert→audioresample→<encoder>→
  filesink`). **Track splitter:** silence detection + visual timeline editor.
- **Interactions:** submits the CD-rip workflow chain; the `encode` node is shared with collection export.
- **Edge cases:** **CD ripping is Linux-only** (low-level `ioctl` drive access via `LinuxDiscService`;
  `IDiscService` is the seam; `WindowsDiscService` not yet built — see the workflow-engine memory).
  `DeleteSourcesAfterEncode` is declared by the submitter (true for rip scratch WAVs, false for library export).

### 10.4 Podcasts (`Plugins/Feature/Podcast.Plugin`)
- **Need:** a full built-in podcast client.
- **Tech:** `PodcastContext`; discovery across **iTunes** + **PodcastIndex**; RSS reader; subscriptions +
  episode browsing; **episode downloads** via a dedicated download service; artwork/metadata handled like the
  music library.
- **Edge cases:** a `PodcastFeed` derives from `TrackCollection` (so it exports through the same collection-export
  path); un-downloaded episodes carry a URL, downloaded ones a `LocalPath` — `ResolvePath` passes each through.

### 10.5 Jukebox (`Plugins/Feature/Jukebox.Plugin`)
- **Need:** party feature — guests queue requests from their phones.
- **Tech:** `JukeboxContext`; guests sign in (name + email); **per-user cooldowns** (configurable, on by
  default); dedicated now-playing room view. Queue changes flow over `JukeboxQueueChangedEvent`. **This is the
  one plugin that also references `Aurena.Remote.Abstractions`** (it's guest-facing over the web server).
- **Interactions:** surfaced through `RemoteWeb.Plugin`'s web UI; plays through the shared engine.

### 10.6 Playlists (`Plugins/Core/Playlists.Plugin`)
- **Need:** hand-built and rule-driven playlists that keep themselves current, plus AI generation. Deep dive:
  `docs/playlists.md`.
- **Tech:** `PlaylistContext`. **Manual** (drag-drop reorder) + **Smart** (a *query*: rules over track/album/
  artist/genre/duration/rating/play-count/last-played/date-added, AND/OR, sort, cap 50/100/500/∞) that
  **auto-refresh** on open. **Live preview** while editing (running match count + sample). **Built-in smart
  playlists:** Most Played, Recently Played, Never Played, Highest Rated, Forgotten Favourites, Recently Added
  (read-only). Convert-to-static, copy-playlist. **Automatic play history** feeds play-count/last-played rules.
  **AI playlists** via `AudioMuse` (sound-aware) + Ollama/Gemini. Mixed-source (library + retro).
  Registration is split: `RegisterPlugin.cs` + `PlaylistsRegistration.cs`.
- **Interactions:** exposed over web UI + Subsonic; playlist snapshots derive from `TrackCollection` and export
  through §9. See memory `playlist-delta-save-deferred`, `playlist-snapshot-boundary-plan` for deferred work.

### 10.7 EQ & audio processing — see §8. Editors live in `Aurena.UI/Editors/AudioProcessing`.

### 10.8 Skins & theming
- **Need:** full personalisation from accent tweak to complete skin.
- **Tech:** `.skin` packs in a `skins/` folder (seeded on first run), picked in Appearance settings. Every part
  optional (colours per light/dark variant, surfaces w/ images+translucency, fonts + UI zoom, **ornament
  borders** — vector frame borders, layout: transport top/bottom, editor left/right). **Live skinning:** applies
  with a cross-fade; skins folder watched; authoring live-reload; malformed skins reported. Code:
  `Aurena.Core/Skins`, `Aurena.App/Skins/SkinService.cs`, `Aurena.UI/Themes`, `Aurena.App/Themes/*`. See memories
  `skin-brush-naming-convention`, `overlay-bitmap-hidpi-gotcha`, `custom-borders-ornamentframe`,
  `user-skins-appearance-plan`.

---

## 11 · Remote / web / Subsonic / assistant

- **`RemoteWeb.Plugin` (Core):** hosts an embedded ASP.NET Core server as a hosted service (`RemoteWebService`),
  serving the built **Angular** app from `wwwroot/` (source in `Aurena.Web/ClientApp`) + a JSON API + **Server-Sent
  Events** (`Sse/`) for real-time desktop⇄web state sync (playback state, current track, volume, even the active
  theme). Mobile-first, installable (add-to-home-screen). See `Aurena.App/REMOTE-UI.md`, `docs/RemoteWeb.md`. Default
  port `8989`.
- **`Subsonic.Plugin` (Core):** a hosted server implementing the Subsonic protocol so third-party clients
  (Symfonium, DSub, Ultrasonic) can stream the collection. Plugins contribute their catalogue via Subsonic
  integration registrations (e.g. `Album.Plugin/Integrations/Library`); endpoints read through the shared
  `ITrackStore`. Covers library browsing + playlists.
- **`Assistant.Plugin` (Core):** a conversational agent powered by **local Ollama** driving a tool surface wired
  into the running app — **transport** (`PlaybackTools`), **discovery** (`DiscoveryTools`), **library**
  (`LibraryTools`). It drives the *same* engine and library the buttons do. Also exposes a built-in **MCP
  server** (`AssistantMcpService`) — **loopback-only**, independent of the web server — so external MCP clients
  (Claude Code, MCP Inspector) can drive the player. Because entry points arrive off the bus lane, tools
  **publish events / commands** rather than mutating engine state directly (§7 lane rule). See memories
  `mcp-assistant-*`, `assistant-conversation-memory`.
- **`Kiosk.Plugin` (Core):** Raspberry Pi hi-fi appliance mode — Wi-Fi (`NmcliWifiService`), Bluetooth,
  audio-output, display (`KscreenDisplayService`) controls, with real (`nmcli`/`pactl`/`kscreen`/`systemctl`)
  impls and in-memory fakes (`Fake*Service`) selected by `--testmode` so controls work on a dev box. See
  `Aurena.App/RASPBERRY-PI.md`, memory `pi-gen-image-release-plan`.

**Unifying point:** web browse, Subsonic, jukebox and in-app playback all hydrate through the same
`ITrackStore.GetHydratedItemAsync` seam.

---

## 12 · Things you must know before changing code (gotchas)

1. **The host cannot name a plugin type.** Host→plugin is `ReferenceOutputAssembly="false"`; discovery is
   reflective. Never add a compile-time host reference to a plugin, and never hardcode one plugin's feature into
   another's UI — features are *discovered*. A plugin's absence removes functionality, never correctness.
2. **`internal` is the default.** Treat every `public` as guilty until it names an out-of-assembly consumer.
   **Never widen visibility for tests** — `InternalsVisibleTo` already exposes internals to the test project.
3. **The `ServiceProvider` must stay pinned.** The bus holds subscribers **strongly**, so bus-only singletons
   (`SettingsPersistenceService`, hosted services) are reachable *only* through the container. `App` pins the
   provider in a field for the app's lifetime — drop it and those singletons get GC'd and silently stop working.
   This is a real, documented hazard.
4. **Bus-lane ownership (build-checked `AURBUS001/002`).** Mutate a subscriber's shared state only inside its own
   handlers. Off-lane entry points (UI, remote, assistant) must **publish an event** and let a handler apply the
   change. Don't `Task.Run` / `_ = XxxAsync()` / `async void` inside a bus subscriber (escapes the serial guard —
   see the `message-bus-serialization-guard` skill).
5. **UI thread marshalling (build-checked `UiThreadMarshallingAnalyzer`).** ViewModels derive from
   `ViewModelBase` and marshal UI writes through `OnUi`/`RunOnUi`/`SubscribeOnUi` — **never** static
   `Dispatcher.UIThread`. Bus handlers arrive off the UI thread; an un-marshalled `ObservableCollection`/bound
   property write races Avalonia and fails intermittently. (Views/controls/code-behind *may* use
   `Dispatcher.UIThread`.) See `docs/ui-threading.md`, `ui-thread-marshalling` skill.
6. **Event immutability (build-checked `AUREVT001`).** Every bus payload is deeply immutable. A collection-carrying
   event uses `TrackCollectionSnapshot` (via `PublishTrackChange`), never a live `TrackCollection`/`Album`/
   `Playlist`/`RetroTrackCollection`. New mutable families need their own snapshot + guard.
7. **Event classification is a build gate.** Adding an `AppEvent` without `IDomainEvent`/`IIntegrationEvent`
   fails the suite (`EventClassificationAssert`). Domain events stay `internal` in the module's `Events/`;
   integration events go `public` in `Aurena.Core/Events/Integration/`.
8. **Repositories stage only; the scope owner commits once** via `IUnitOfWork<TContext>`. Don't call
   `SaveChanges` in a repository.
9. **One SQLite file, many contexts — never cross tables.** All contexts route through
   `AurenaSqliteOptions.UseAurenaSqlite` with their own history table. Add migrations via `add-migration.sh`;
   compiled models are regenerated under the `EF_TOOLING` symbol.
10. **Workflow nodes must be idempotent & self-verifying** (they re-run on retry/recovery) and must **not** write
    a plugin's DB on their own thread — go through the owning lane or a version-gated service call.
11. **Typed IDs are source-generated** (`[PrefixedGuidId]`, analyzer `AURID001`) — don't hand-roll a GUID wrapper
    id; use the generator (see `prefixed-guid-typed-ids` skill). A `TrackId` can't be passed where an `AlbumId`
    is expected.
12. **British English spelling in identifiers** (build-checked `uk-english-spelling` skill): `Colour`,
    `Equaliser`, `Normalise`, `Behaviour`, `Catalogue`, `Centre` — in code we own (framework/vendored/persisted
    names left alone).
13. **Prefer changes that make the codebase smaller.** When behaviour changes, delete what it orphans in the same
    change. When fixing a bug, **write the failing test first** (red), confirm red, then fix to green.
14. **Cross-plugin contracts go in `Aurena.Extensibility` (contracts only)** — never a plugin's domain type, and
    never hoist a node's parameter type into the engine (`Aurena.Workflow*` may not name album/subsong/episode).
15. **The house analyzers are build *errors*, not warnings** (memory `house-analyzers-are-build-errors`). A rule
    violation fails the build.

**Platform gotchas:** macOS re-execs once for `DYLD_FALLBACK_LIBRARY_PATH` (GStreamer) and has **no CD ripping**;
Linux is the primary target (+ Pi kiosk); Windows bundles the audio runtime. The `Avalonia/` tree is **vendored**
(an `ItemsRepeater` fork + IconPacks) and shielded from repo build defaults — don't apply house rules there.

---

## 13 · Technical reference & glossary

### 13.1 Glossary

| Term | Meaning |
|---|---|
| **Media Pool** | A registered library root (local/NAS/external). Multiple pools present as one library; track paths are relative to their pool (`IMediaPoolService.ResolvePath`). |
| **Sidecar metadata** | Per-track/album metadata stored alongside files; survives tag rewrites. |
| **TrackCollection** | The shared base for any playable set (`Album`, `PlaylistSnapshot`, `RetroTrackCollection`, `PodcastFeed`). Lives in `Aurena.Core/Models`. |
| **TrackCollectionSnapshot** | The immutable freeze of a `TrackCollection` used on bus events. |
| **Hydration** | Loading a collection's full track list on demand (`ITrackStore.GetHydratedItemAsync`); summaries are resident, tracks aren't. |
| **Engine contributor** | `IEngineContributor` — a plugin's declaration of "I play these extensions", collected by the routing engine. |
| **Domain event** | `IDomainEvent` — module-private, `internal`, in `Events/`. |
| **Integration event** | `IIntegrationEvent` — cross-assembly, `public`, immutable, in `Aurena.Core/Events/Integration/`. |
| **Command** | `IAppCommand` — an imperative "do this"; result returns as a notification. |
| **Serial lane** | A subscriber instance's FIFO queue; its handlers never overlap. |
| **Workflow node** | One operation in a linear workflow, resolved by logical-name string. |
| **Reconcile-over-outbox** | Idempotent push + durable retry queue + scan-based healing, instead of a durable outbox. |
| **HVSC / STIL** | High Voltage SID Collection / its song-length+info metadata; the retro SID engine is aware of both. |
| **Kiosk / appliance** | Borderless full-screen Pi hi-fi mode with hardware controls. |
| **MCP** | Model Context Protocol — the assistant's loopback-only external control endpoint. |

### 13.2 Key types (where to start reading)

| Concern | Type(s) | File |
|---|---|---|
| Plugin contract | `IPluginRegistration`, `MediaPluginViewModel`, `DataTemplates` | `Aurena.UI/` |
| Plugin discovery | `PluginManager.ScanAndRegister` | `Aurena.App/Plugins/PluginManager.cs` |
| Startup | `Program.Main`, `App`, `StartupOrchestrator`, `ServiceCollectionExtensions` | `Aurena/` |
| DI seam per module | `AurenaSqliteOptions.UseAurenaSqlite`, `UnitOfWork<TContext>` | `Aurena.Infrastructure/Data/` |
| Message bus | `IMemoryMessageBus`, `MemoryMessageBus` | `Aurena.Core/MessageBus/`, `Aurena.Infrastructure/MessageBus/` |
| Event base | `AppEvent`, `IDomainEvent`, `IIntegrationEvent`, `IAppCommand` | `Aurena.Core/Events/` |
| Playback | `IMediaPlayerEngine`, `RoutingMediaPlayerEngine`, `IEngineContributor`, `GStreamerPcmBridge` | `Aurena.Core/Services/`, `Aurena.Audio/` |
| Hydration | `ITrackStore`, `ITrackSource` | `Aurena.Core/` |
| Workflow | `IWorkflowEngine`, `WorkflowDefinition`, `WorkflowNode<T>`, `FileCopyNode`, `WorkflowScheduler`/`Executor`/`RecoveryService` | `Aurena.Workflow(.Abstractions)/` |
| Typed IDs | `[PrefixedGuidId]`, `PrefixedGuidIdSourceGenerator` | `Aurena.Core/TypedIds/`, `Aurena.CodeGeneration/` |
| Paths | `AurenaPaths` | `Aurena.Core/` |
| Test guards | `EventClassificationAssert`, `SyncBus`, `ImmediateDispatcher` | `Aurena.Testing/` |

### 13.3 Data / persistence reference

- **Storage:** one SQLite file; contexts: `AurenaContext`, `AlbumContext`, `RetroContext`, `PodcastContext`,
  `JukeboxContext`, `EncodingProfileContext`, `PlaylistContext`, `WorkflowEngineContext` — each with its own
  `__…MigrationsHistory` table and compiled model.
- **Reconciliation:** `PendingReconciliation` rows + `ReconciliationProcessor`/`ReconciliationQueue`
  (`Aurena.Infrastructure/Reconciliation`).
- **Workflow:** `Wf_Workflow` / `Wf_Node` tables (`WorkflowEngineContext`).
- **Settings:** `appsettings.json` in the user data dir (seeded first run, env-overridable); `SettingsPersistenceService`
  persists module state keyed on declared events.

### 13.4 External integrations & APIs

| Integration | Direction | Notes |
|---|---|---|
| **GStreamer** | out | Playback; bundled on Windows, system install on Linux/macOS. |
| **Chromaprint (`fpcalc`)** | out | Acoustic fingerprint per track. |
| **AcoustID → MusicBrainz** | out | Fingerprint → metadata w/ confidence; MusicBrainz disc-ID for CD rip. |
| **iTunes / PodcastIndex** | out | Podcast discovery. |
| **Ollama / Google Gemini** | out | AI playlists + assistant (local-first; Ollama keeps everything on-machine). |
| **AudioMuse** | out | Sound-aware playlist generation. |
| **Subsonic protocol** | in | Third-party clients stream the collection. |
| **Web UI (Angular) + SSE** | in/out | Real-time desktop⇄web sync; jukebox; port 8989. |
| **MCP endpoint** | in | Loopback-only assistant control surface. |

### 13.5 Testing

- Every module has a matching `*.Tests` project; `EventClassificationAssert` runs from each as a build gate.
- **Test through the public surface** (`InternalsVisibleTo` exposes internals); never widen visibility for tests.
- **Behavioural over implementation** — assert on an observable state mutation; use `SyncBus` /
  `ImmediateDispatcher` to make bus/dispatch deterministic and those mutations synchronously observable.
- **Red-first for bug fixes.**

### 13.6 Build / CI / packaging

- `Directory.Build.props` (net10.0, nullable, implicit usings) + `Directory.Packages.props` (central package
  versions). `Plugins/Directory.Build.props` imports the root defaults; `Avalonia/Directory.Build.props` halts
  upward discovery to shield vendored trees.
- `add-migration.sh` (EF migrations), `coverage.sh`, `azure-pipelines.yml`, `mirror-to-github.yml` /
  `.github/workflows` (the GitHub mirroring being added on the current branch).
- Packaging: `build-scripts/{linux,macos,windows}`, `deploy/pi5` (Pi image), `docs/multi-platform-bundling.md`,
  `docs/building-macos.md`.

### 13.7 Where the deeper "why" lives

- **In-repo docs:** `docs/ARCHITECTURE.md` (caveat: predates the plugin reorg), `docs/message-bus.md` +
  `docs/message-bus-deep-dive.md`, `docs/playlists.md`, `docs/workflow-engine.md` + `docs/workflow-engine-plan.md`,
  `docs/retro-search-plan.md`, `docs/retro-virtualization-plan.md`,
  `docs/domain-integration-event-separation-plan.md`, `docs/ui-threading.md`, `docs/creating-skins.md`,
  `docs/multi-platform-bundling.md`, and host-local `Aurena/{MEDIA_ENGINE,REMOTE-UI,RASPBERRY-PI}.md`.
- **Durable decisions / deferrals / status:** `.claude/memory/` (indexed by `MEMORY.md`) — deferred work
  (library export, playlist delta-save, SID seek snapshots), platform-support status, macOS bundling, the
  vendored-NostalgicPlayer constraint, the refactoring backlog, and the workflow-engine roadmap.
- **Enforced rules (the contract you must obey):** `CLAUDE.md` at the repo root, plus the `.claude/skills/`
  analyzers.

---

## Findings / Open questions / Next steps

**Findings.** Aurena is a mature, unusually disciplined micro-kernel: a reflective plugin host over one DI
container and one SQLite file, decoupled by an in-process serial-dispatch bus with a build-enforced event
taxonomy. Its distinctive, hard-to-reverse invariants (reflective plugin loading, per-subscriber serial lanes,
domain/integration event split, immutable payloads, staging repositories, source-generated typed IDs) are all
**build-checked**, so the biggest risk when changing code is violating one of the analyzers in §12 rather than
runtime breakage.

**Open questions (verify in source before relying on them):**
- Exact `ITrackStore` / `ITrackSource` member signatures (this doc names the seam, not the full surface).
- The precise host `IHostedService` start order (documented as important; read `StartupOrchestrator` for the list).
- Whether the stale bare `Plugins/*.Plugin` folders are fully removed or still built by anything (they appeared
  to hold only `bin/obj`).

**Next steps for a maintainer picking this up:** read `CLAUDE.md` → this file → the specific `docs/*` deep dive
for your feature → the `.claude/memory/` entry for its status/deferrals, *then* open code. Run the module's test
project early — the event-classification and analyzer gates will tell you fast if a change crosses a boundary.
