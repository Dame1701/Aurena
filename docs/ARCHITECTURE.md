
# Aurena — Architectural Overview

> Audience: a senior developer or architect seeing this codebase for the first time.
> Goal: explain how the pieces fit together — the shape of the system, the boundaries,
> and the patterns that recur — without reproducing the source.

For the deep dives this overview links to, see the companion docs in this folder:
[`message-bus.md`](message-bus.md), [`playlists.md`](playlists.md),
[`domain-integration-event-separation-plan.md`](domain-integration-event-separation-plan.md),
[`retro-search-plan.md`](retro-search-plan.md), and the host-local notes under `Aurena/`
(`MEDIA_ENGINE.md`, `REMOTE-UI.md`, `RASPBERRY-PI.md`).

---

## 1. What Aurena is, architecturally

Aurena is a **local-first, cross-platform desktop music application** built as a small **host
that loads independent feature plugins**. It is *not* a monolith with a plugin folder bolted
on: the host is deliberately thin, and most user-facing capability (album library, retro/chiptune
playback, podcasts, CD/encoding, the jukebox) lives in plugins that the host discovers and wires
up at startup.

The defining architectural decisions are:

1. **One process, one DI container, many modules.** The host and every plugin share a single
   `IServiceCollection` / `IServiceProvider`. Plugins are not sandboxed in separate AppDomains or
   processes — they are trusted, first-party assemblies that contribute services into the shared
   container.
2. **One SQLite file, many `DbContext`s.** Each module owns its own EF Core context, entities and
   migration history, but they all map onto the *same* physical database file. Modules never reach
   into each other's tables.
3. **Decoupling via an in-process message bus, not direct references.** Modules communicate through
   a publish/subscribe bus carrying immutable events, classified as either *domain* (module-private)
   or *integration* (cross-assembly) contracts.
4. **`internal` by default.** Visibility is a load-bearing boundary tool — `public` is only used
   when an out-of-assembly consumer can be named. This is what keeps the plugin model honest (see
   [`CLAUDE.md`](../CLAUDE.md) for the full rules).

The stack: **.NET 10**, **Avalonia** + **ReactiveUI** (desktop UI), **EF Core + SQLite** (storage),
**GStreamer** (audio), **Lucene.NET** (search), an embedded **ASP.NET Core** host + **Angular**
client (remote/web), and **TagLibSharp / Chromaprint / AcoustID / MusicBrainz** (metadata).

---

## 2. Solution topology

The solution is a set of layered class libraries plus the host executable, the dynamically-loaded
plugins, and the test projects.

### Core libraries (shared by host and plugins)

| Project | Role | Notable contents |
|---|---|---|
| **`Aurena.Core`** | The contract layer. Interfaces, abstractions, models, events, typed IDs. Depends on almost nothing (DI + logging abstractions only). Everything else depends on it. | `ITrack`/`ITrackSource`/`ITrackStore`, `IMediaPlayerEngine`, `IEngineContributor`, `AppEvent` + `IDomainEvent`/`IIntegrationEvent`/`IAppCommand`, `Events/Integration/*`, `Models/` (`TrackCollection`, `MediaPool`), `TypedIds/`, `Reconciliation/` contracts, `AurenaPaths`. |
| **`Aurena.Infrastructure`** | Concrete cross-cutting infrastructure. EF Core, repositories, the message bus implementation, reconciliation engine, search primitives, settings persistence. | `AurenaContext`, `AurenaSqliteOptions`, `UnitOfWork<TContext>`, `MemoryMessageBus`, `ReconciliationProcessor`, `LuceneTextIndex`, `SettingsPersistenceService`. |
| **`Aurena.UI`** | Shared UI building blocks and the **plugin contract**. Avalonia/ReactiveUI base classes, value converters, behaviours, the editors framework. | `IPluginRegistration`, `MediaPluginViewModel`, `ISearchResultsViewModel`, `DataTemplates`, `Editors/`, icon system. |
| **`Aurena.Audio`** | The GStreamer-backed playback engine and its routing/mixing/EQ/crossfade machinery. | `RoutingMediaPlayerEngine`, `GStreamerPcmBridge`, `CrossfadeOrchestrator`, `AutoEqualizerCoordinator`. |
| **`RemoteWeb.Plugin`** | The embedded HTTP/SSE server that serves the web client and the real-time desktop⇄web sync. A loader-discovered Core plugin. | `RemoteWebService` (hosted service), `Sse/`, `Dtos/`, bundled `wwwroot/` (built Angular app). |
| **`Playlists.Plugin`** | The playlists module (manual + smart playlists). A loader-discovered Core plugin with its own EF context and registration. | `PlaylistContext`, `RegisterPlugin`. See [`playlists.md`](playlists.md). |
| **`Aurena.CodeGeneration`** | Roslyn **source generator** (referenced as an analyzer, no runtime assembly). Generates the strongly-typed ID structs. | `PrefixedGuidIdSourceGenerator`. |
| **`Aurena.Testing`** | Shared test infrastructure used by every test project. | `EventClassificationAssert` (build-checks the domain/integration event rules), `SyncBus`, `ImmediateDispatcher`. |

### The host

| Project | Role |
|---|---|
| **`Aurena`** | The executable and **composition root**. Avalonia `App`, startup sequencing, plugin discovery (`PluginManager`), the main window shell + host view models, the Subsonic server, the kiosk/appliance integration, and the EF migrations for the core context (`Data/Migrations`). |

### Dynamically-loaded plugins (`Plugins/`)

Each is a self-contained feature module with its own `DbContext`, entities, view models, views and
an `IPluginRegistration`. They reference `Aurena.Infrastructure` / `Aurena.UI` (and usually
`Aurena.Core`, though some pick it up transitively) with `Private="false"` — the host already ships
those assemblies, so plugins bind to the host's copies rather than duplicating them.

Crucially, **the host references the plugins with `ReferenceOutputAssembly="false"`** (see
`Aurena.Linux/Aurena.Linux.csproj`): the `ProjectReference` exists only to force build ordering and copy each
plugin's output into the host's `Plugins/` directory — it creates **no compile-time link**. The host
cannot name a plugin type; discovery is purely reflective at runtime (§4). This is the mechanical fact
behind the micro-kernel claim.

- **`Album.Plugin`** — the primary music library: media-pool scanning, fingerprinting/metadata,
  album grid, track lists, search, duration-fix and merge tools, Subsonic integration.
- **`RetroFormats.Plugin`** — SID/chiptune/tracker playback at HVSC scale (~58k subsongs); its own
  Lucene search and on-demand collection hydration (see [`retro-search-plan.md`](retro-search-plan.md)).
  (References `Aurena.Infrastructure` / `Aurena.UI` plus its vendored playback libs; `Aurena.Core`
  comes in transitively.)
- **`Podcast.Plugin`** — discovery, RSS subscriptions, offline episode downloads.
- **`Jukebox.Plugin`** — guest request queue with per-user cooldowns. The one plugin that also
  references the **`Aurena.Remote.Abstractions`** contract, since the jukebox is guest-facing over the web server.
- **`AudioTransformation.Plugin`** — CD ripping and FLAC/MP3/AAC/OGG encoding profiles.

### Dependency direction

```
                 Aurena (host / composition root)
                 │  loads ▼ at runtime (ReferenceOutputAssembly="false")
   ┌─────────────┴──────────────┐        Plugins/*  (Album, Retro, Podcast, Jukebox, …)
   │                            │              │
   ▼                            ▼              ▼
Aurena.Audio   RemoteWeb.Plugin   Playlists.Plugin    (Jukebox.Plugin also ──► RemoteWeb.Plugin)
   │                │                │
   │                │                ├──► Aurena.UI ──┐
   │                │                │                ├──► Aurena.Core ◄── (analyzer) Aurena.CodeGeneration
   │                │                └──► Aurena.Infrastructure ──┘
   └────────────────┴───────────────────────────────────────────► Aurena.Core
```

`Aurena.UI` and `Aurena.Infrastructure` are **siblings**: both point straight at `Aurena.Core`, and
`Aurena.UI` does **not** depend on `Aurena.Infrastructure`. So UI building blocks see only Core
contracts — never EF, repositories, or the bus *implementation*. `Aurena.Core` is the sink everything
points at; it points at nothing application-specific. Plugins never reference each other — the only
ways one module affects another are (a) shared `Aurena.Core` contracts and (b) integration events on
the bus.

---

## 3. The composition root and startup sequence

The host is an Avalonia app, but startup is hand-orchestrated rather than using the generic host
builder, because the UI (a splash screen) has to come up *before* the container is built so the user
sees progress while plugins load and the search index warms up.

`Program.Main` (`Aurena.App/Program.cs`) does the bare minimum before Avalonia:
- Installs a **bootstrap Serilog logger** so failures in the very early path (settings load) land in
  `bootstrap.log` instead of vanishing.
- Handles platform quirks: pins culture, suppresses a benign Linux DBus shutdown exception, and on
  macOS **re-execs the process once** with `DYLD_FALLBACK_LIBRARY_PATH` set so Homebrew GStreamer
  dylibs resolve (dyld captures that variable at process start, so it must be set before managed code
  runs).
- Picks an X11 rendering backend (GLX → EGL → software) — relevant to the Raspberry Pi kiosk target.

The composition root is split across two types. `App.OnFrameworkInitializationCompleted`
(`Aurena.App/App.axaml.cs`) handles the early, UI-bound steps and then hands the rest to a
`StartupOrchestrator` (`Aurena.App/StartupOrchestrator.cs`), which it drives through an `IStartupView`
abstraction it implements (so the orchestrator reports status and reveals the main window without
depending on Avalonia types). Together they run roughly this sequence:

*In `App.axaml.cs`:*

1. **Configuration.** Seeds a user-editable `appsettings.json` into the shared data directory on first
   launch, then builds `IConfiguration` from it (+ environment variable overrides).
2. **Logging handoff.** Builds the configured Serilog logger from config, retires the bootstrap log.
3. **Splash up.** Applies the persisted theme/resolution, shows `SplashWindow`, then does everything
   else on a background thread so the splash stays responsive.
4. **Register host services** into a fresh `ServiceCollection` via a series of extension methods —
   `AddInfrastructure()`, `AddServices(config)`, `AddAudioEngine()`, `AddUiServices()`,
   `AddViewModels()`, `AddEditors()`. Plugin services (Subsonic, RemoteWeb, Playlists, …) are *not*
   registered here — each plugin contributes its own via `IPluginRegistration` when the loader scans
   them in `RunAsync()`. The host then constructs the `StartupOrchestrator` and `await`s its `RunAsync()`.

*In `StartupOrchestrator.RunAsync()`:*

5. **Discover and register plugins** (`PluginManager.ScanAndRegister`, see §4) into the *same*
   collection.
6. **Build the provider** (`collection.BuildServiceProvider()`). This is the single container for the
   whole process. It is held in a field on `App` for the app lifetime (see the GC note in §6).
7. **Start hosted services.** All `IHostedService` registrations (DB initializer, reconciliation
   processor, remote API, Subsonic server, search-index builders) are started in turn. The splash is
   **gated** on these — e.g. the search index is built inside a hosted service's `StartAsync`, so the
   splash shows real indexing progress and the main window only opens once they complete.
8. **Construct the media engine eagerly** (and sync audio output to the bridge) so a native GStreamer
   failure surfaces here (logged) rather than crashing the UI thread later.
9. **Open the main window** (via `IStartupView.ShowMainWindowAsync`, back on `App`), fade out the splash.

This ordering is intentional and tightly coupled — several steps must precede others for correctness
(theme/resolution before the splash, config before the configured logger, the indexing handler
subscribed before hosted services start). The inline comments in `App.axaml.cs` and
`StartupOrchestrator.cs` are the canonical explanation for each constraint.

---

## 4. The plugin model

A plugin is just an assembly in the `Plugins/` directory whose folder name matches its DLL and which
exposes one `IPluginRegistration` (`Aurena.UI/IPluginRegistration.cs`):

```csharp
public interface IPluginRegistration
{
    void RegisterServices(ServiceCollection services);
    void RegisterDataTemplates(DataTemplates globalDataTemplates);
}
```

`PluginManager.ScanAndRegister` (`Aurena.App/Plugins/PluginManager.cs`) is deliberately small and
defensive:

- Enumerates each subdirectory, `Assembly.LoadFrom`s the matching DLL.
- Finds the single concrete `IPluginRegistration` via reflection (handling
  `ReflectionTypeLoadException` so a missing transitive dependency logs and skips rather than aborting
  the whole load).
- Instantiates it, calls `RegisterServices` (contributing into the shared collection) and
  `RegisterDataTemplates` (registering view-model→view mappings into the global `DataTemplates`).
- **Any plugin failure is isolated**: it is logged and skipped; the app still starts.

A representative registration (`Plugins/Album.Plugin/RegisterPlugin.cs`) shows the convention — the
plugin groups its own service-registration extension methods and declares its settings-persistence
contracts and its DataTemplate mappings:

```csharp
public void RegisterServices(ServiceCollection services)
{
    services.AddSettingsPersistence(p => { p.Register<AlbumSortChangedEvent>("Album.Plugin", ...); });
    services.AddEngineServices();      // contributes IEngineContributor
    services.AddDataServices();        // its own DbContext + repositories + IUnitOfWork<AlbumContext>
    services.AddTrackServices();       // its ITrackSource / ITrackStore
    // … etc
}

public void RegisterDataTemplates(DataTemplates t)
{
    t.RegisterTemplate(typeof(AlbumsPluginViewModel), typeof(AlbumsPluginView));
    // …
}
```

Because everything lands in one container, a plugin can both **consume** host contracts
(`IMemoryMessageBus`, `IMediaPoolService`, `ITrackStore`, `IUnitOfWork<T>`) and **contribute**
implementations of host contracts (`IEngineContributor`, `IMediaScanProvider`, Subsonic integrations,
`IHostedService`s) that the host resolves polymorphically — without the host ever naming the plugin.

How a plugin surfaces in the UI: it registers a `MediaPluginViewModel` subclass
(`Aurena.UI/MediaPluginViewModel.cs`) which the host's `MediaPluginsHostViewModel` displays as a tab.
That base class defines the host↔plugin UI contract: `Icon`, `FriendlyName`, search capability
(`SupportsSearch` + `SearchResultsViewModel`), sort options, scanning, `OwnsCollection(...)` (so the
host can route a remote-control browse into the right tab), and an `InitialiseAsync` hook driven by
ReactiveUI's `WhenActivated`.

---

## 5. Dependency injection

- **One container for the whole process.** Host services and all plugin services are registered into
  the same `ServiceCollection` and resolved from the same `ServiceProvider`. There is no per-plugin
  child container.
- **Lifetime conventions.** Long-lived collaborators (engine, message bus, services, view models that
  back persistent UI) are **singletons**. EF `DbContext`s, their repositories and their matching
  `IUnitOfWork<TContext>` are **scoped**, so the unit of work and the repositories in a given scope
  share one change tracker (see §6).
- **Polymorphic contribution via `IEnumerable<T>`.** Cross-cutting extension points are collected by
  injecting `IEnumerable<TContract>`: the routing engine takes `IEnumerable<IEngineContributor>`, the
  host starts every `IEnumerable<IHostedService>`, etc. Adding a plugin that registers one more
  implementation extends behaviour with zero host changes — the open/closed seam of the architecture.
- **Eager activation for bus-only singletons.** Some singletons only do work by subscribing to the bus
  in their constructor and are not otherwise referenced. They are resolved explicitly at startup
  (`ActivateAudioServices()`, the `AutoEqualizerCoordinator`) so they actually come into existence.

---

## 6. Data layer

### One file, many contexts

Every module defines its own `DbContext` — `AurenaContext` (core/media-pools/ratings/track-index),
`AlbumContext`, `RetroContext`, `PodcastContext`, `JukeboxContext`, `EncodingProfileContext`,
`PlaylistContext` — and **all of them point at the same SQLite file**.

The shared seam is `AurenaSqliteOptions.UseAurenaSqlite(...)` (`Aurena.Infrastructure/Data`): every
context routes its connection setup through this one method, which sets the data-source path, applies a
connection interceptor for concurrency PRAGMAs, and — crucially — gives each context **its own
migrations history table** (e.g. `__AurenaMigrationsHistory`). So the contexts coexist in one file
without their migrations colliding, and each module migrates independently. This is also the single
place a future provider swap (e.g. PostgreSQL) would touch.

Each context calls `UseModel(...Instance)` to bind an EF Core **compiled model** (the `CompiledModels/`
folders) — a startup-time performance optimisation that skips runtime model building, guarded by an
`EF_TOOLING` symbol so the EF design-time tools still rebuild the model when generating migrations.
Migrations are added via the repo's `add-migration.sh`.

### Repository + Unit of Work

Two conventions keep transaction boundaries explicit and prevent partial writes:

- **Repositories stage only.** A repository's write methods `Add`/`Update`/`Remove` against the change
  tracker but **never call `SaveChanges`**. This is a documented rule in `CLAUDE.md`.
- **The scope owner commits once** via `IUnitOfWork<TContext>` (`Aurena.Infrastructure/Data/UnitOfWork.cs`).
  It is generic over the context so a single implementation serves every module unambiguously in the
  shared container — each closed `IUnitOfWork<AlbumContext>`, `IUnitOfWork<RetroContext>`, … is a
  distinct registration resolving the *same scoped context instance* its repositories use. The caller
  decides the transaction boundary by calling `SaveChangesAsync` once for the whole unit of work.

### GC subtlety

The message bus holds subscribers **strongly** (§7), so a subscriber lives as long as its subscription
is undisposed — which, for the singletons that make up almost every subscriber, means as long as the
container does. The host therefore pins the **`ServiceProvider` itself** in an `App` field: singletons
whose only job is to react to bus events (e.g. `SettingsPersistenceService`, the hosted services) aren't
reachable through the UI object graph, so the container is their sole root. Drop that reference and they
would be collected and silently stop working. This is a real, documented hazard, not incidental.

---

## 7. Eventing: the in-process message bus

`IMemoryMessageBus` (implemented by `MemoryMessageBus` in `Aurena.Infrastructure`) is the
publish/subscribe backbone that lets the host and plugins stay decoupled. The full contract is in
[`message-bus.md`](message-bus.md); the load-bearing, compiler-unenforced invariant is:

> **Per-subscriber serial dispatch.** Each subscriber *instance* gets its own serial FIFO queue:
> events are delivered to it one at a time, in publish order, never re-entrantly, and the next event
> never starts until the current handler's `Task` completes. Independent subscribers run concurrently.

The practical payoff: a stateful subscriber can do a read-modify-write **without its own lock**,
because the bus guarantees its handlers never overlap.

The default publish path, `Publish<T>`, is an **asynchronous dispatch** — it enqueues to each
subscriber's serial queue and returns immediately, without awaiting the handlers. (This is *not*
fire-and-forget in the `_ = SomethingAsync()` sense: the caller returns early, but the work is still
tracked and serialised on the subscriber's lane — the bus awaits each handler's `Task`. See
`docs/message-bus.md` for the dispatch-vs-fire-and-forget distinction.) The bus also exposes a `PublishSync<T>` that runs
*synchronous* handlers inline on the calling thread (for high-frequency producers such as audio
callbacks), while async handlers still go through their serial queues. Because inline sync handlers
bypass the queues, `PublishSync` gives **no ordering guarantee relative to `Publish`** — it is only for
subscribers that share no state with `Publish` handlers.

### Event taxonomy (two orthogonal axes)

This is the architecture's most distinctive convention, enforced at build time by
`EventClassificationAssert` in `Aurena.Testing` (run from each test project — an unclassified event
fails the suite). The full rationale is in
[`domain-integration-event-separation-plan.md`](domain-integration-event-separation-plan.md); the rules:

**Axis 1 — scope.** Every `AppEvent` is exactly one of:
- **`IDomainEvent`** — published *and* consumed within one module. Stays `internal`, lives in that
  module's `Events/` folder. The `internal` visibility *mechanically prevents* another module from
  subscribing to it.
- **`IIntegrationEvent`** — a genuine cross-assembly contract (a concrete subscriber in another
  assembly, the host naming the type concretely, or ≥2 modules sharing it). Made `public`, lives in
  `Aurena.Core/Events/Integration/`. **Integration events are deeply immutable** — IDs, value-type
  DTOs, enums, `ImmutableArray<T>` — never a live EF entity. (One documented exception:
  `MediaEngineTrackChangedEvent` carries a live `TrackCollection`, treated read-only by handlers.)

A module may subscribe to other modules' integration events only — never their domain events; the
visibility rule enforces this for free.

**Axis 2 — intent.** Orthogonal to scope:
- **Command** (`IAppCommand`) — an imperative request for *one* owner to *do* something; the outcome
  comes back as a separate notification.
- **Notification** (no marker, the default) — a past-tense fact that already happened
  (`…Added`/`…Changed`/`…Completed`).

Same bus carries both; the marker is intent metadata, not routing. (`IAppCommand`, not `ICommand`, to
avoid colliding with MVVM's `System.Windows.Input.ICommand`.)

### Reconciliation, not an outbox

Aurena deliberately does **not** use a durable outbox/inbox. Instead it uses
*reconcile-over-outbox*: idempotent in-process push, plus a durable retry queue
(`PendingReconciliation` rows + `ReconciliationProcessor`/`ReconciliationQueue` in
`Aurena.Infrastructure/Reconciliation`, started as a hosted service) and scan-based reconciliation to
heal anything missed. The integration-event set is kept explicit so a real outbox *could* be bolted on
later cheaply, but the design choice is that it isn't needed for a single-process local-first app.

---

## 8. Audio engine

Playback lives entirely in `Aurena.Audio` behind the `IMediaPlayerEngine` contract
(`Aurena.Core/Services/IMediaPlayerEngine.cs`, documented in `Aurena.App/MEDIA_ENGINE.md`). The registered
engine is `RoutingMediaPlayerEngine`, a **composite/strategy** that owns no codec itself.

- **Per-format engines via `IEngineContributor`.** Each plugin that can play something contributes an
  `IEngineContributor` declaring the file extensions it handles and a factory for an engine that plays
  them (`AlbumEngineContributor`, `RetroMediaPlayerEngineContributor`). The router injects
  `IEnumerable<IEngineContributor>`, flattens them into an extension→factory dictionary, and dispatches
  `Load(track)` to the right backing engine by extension. Adding a new playable format = shipping a
  plugin with one more contributor; the router and the rest of the app are untouched.
- **GStreamer + a PCM bridge.** The actual audio path runs through `GStreamerRuntime` and
  `GStreamerPcmBridge` (built by `GStreamerPcmBridgeFactory` at 44.1 kHz/stereo). The bridge is where
  the 10-band EQ (`GStreamerEqualiserController`) and PCM tapping happen; the VU meter's band analysis
  is a read-only pad probe beside the chain (`VuAnalysisProbe` → `SpectrumBandAnalyser`) rather than an
  element in it, so it reads every format the bus carries and adds nothing to the pipeline — chiptune/tracker engines render PCM and feed it through the same bridge, so EQ,
  metering and crossfade apply uniformly regardless of source.
- **Crossfade/gapless** is coordinated by `CrossfadeOrchestrator`; the router preloads the next track
  and runs a position timer to fire fades at the configured threshold.
- **Auto-EQ** (`AutoEqualizerCoordinator`) listens on the bus for the playing collection's genres and
  resolves an EQ curve — a good example of a bus-driven singleton that must be eagerly activated (§5).
- Audio output device routing (kiosk/appliance) is plumbed through bus events
  (`AudioOutputDeviceChangedEvent`).

---

## 9. UI layer

- **Avalonia + ReactiveUI, MVVM throughout.** View models derive from ReactiveUI types;
  `MediaPluginViewModel` uses `WhenActivated` for activation-scoped subscriptions.
- **View resolution by `DataTemplates`, not by code.** Instead of constructing views, the app maps
  view-model types to view types in a global `DataTemplates` registry. The host registers its own and
  the playlist templates; each plugin registers its own in `RegisterDataTemplates`. Avalonia then
  renders the correct view wherever a VM is placed. This is what lets a plugin own its entire UI
  without the host knowing its concrete types.
- **Host shells.** `MainWindowViewModel` composes the persistent chrome
  (`PlayerTransportViewModel`, `VuMeterViewModel`) and the two content hosts:
  `MediaPluginsHostViewModel` (the plugin tabs) and `EditorsHostViewModel` (the settings/editor
  panels — the editors framework lives in `Aurena.UI/Editors`).
- **Appliance / kiosk mode** (`Aurena/Appliance`) adapts the same UI for a borderless full-screen
  Raspberry Pi hi-fi appliance: Wi-Fi, Bluetooth, audio-output and display services with real
  (`nmcli`/`pactl`/`kscreen`/`systemctl`) implementations and in-memory fakes selected by
  `--testmode` so the controls can be exercised on a dev box. See `Aurena.App/RASPBERRY-PI.md`.

---

## 10. Remote, web and Subsonic

Aurena serves its library to the rest of the LAN while the desktop app runs:

- **`RemoteWeb.Plugin`** hosts an embedded ASP.NET Core server as a hosted service (`RemoteWebService`),
  serving the built Angular app from `wwwroot/` and exposing a JSON API plus **Server-Sent Events**
  (`Sse/`) for real-time desktop⇄web state sync. The Angular source lives in **`Aurena.Web/ClientApp`**
  and is built into the Remote project's `wwwroot`. See `Aurena.App/REMOTE-UI.md`.
- **Jukebox** (`Jukebox.Plugin` + `Aurena.Core/Jukebox`) is a guest-facing request queue with
  per-user cooldowns, surfaced through the web UI; queue changes flow over the bus
  (`JukeboxQueueChangedEvent`).
- **Subsonic API** (`Aurena/Subsonic`) is a separate hosted server implementing the Subsonic protocol
  so third-party clients (Symfonium, DSub, …) can stream the collection. Plugins contribute their
  catalogue via Subsonic integration registrations (e.g. `Album.Plugin/Integrations/Subsonic`), and the
  endpoints read through the shared `ITrackStore`.

A unifying point: web browse, Subsonic, jukebox and in-app playback all hydrate tracks through the same
`ITrackStore.GetHydratedItemAsync` seam (`Aurena.Core/ITrackStore.cs`) — track-less collection
summaries are cheap and resident; full track lists are loaded on demand. This single hydration path is
what makes the HVSC-scale (~58k subsong) retro library tractable.

---

## 11. Cross-cutting concerns

- **Strongly-typed IDs.** `Aurena.CodeGeneration`'s `PrefixedGuidIdSourceGenerator` generates
  prefixed-GUID id structs (in `Aurena.Core/TypedIds`) so a `TrackId` can't be passed where an
  `AlbumId` is expected. It is referenced purely as an analyzer (`ReferenceOutputAssembly="false"`),
  so it adds no runtime dependency.
- **Settings persistence.** `SettingsPersistenceService` (+ `AddSettingsPersistence`) is a generic
  host facility: a module declares "when event *E* fires, persist these fields under key *K*", and the
  host owns the read/write. This is the canonical example of a *generic* host subscriber that does
  **not** promote a module's event to integration status (the host never names the concrete type).
- **Configuration & paths.** `appsettings.json` lives in the user data directory (seeded on first run,
  environment-overridable). `AurenaPaths` (`Aurena.Core`) centralises every on-disk location
  (database, logs, settings, caches) so there is one source of truth for the filesystem layout.
- **Logging.** Serilog, with a bootstrap-then-configured handoff (§3) so even pre-container failures
  are captured.
- **Search.** `LuceneTextIndex` (`Aurena.Infrastructure/Search`) is a generic Lucene primitive (one
  index per instance); album and retro search each compose their own instances over it. Indexes are
  built/refreshed by hosted services and gated on the splash (see
  [`retro-search-plan.md`](retro-search-plan.md)).

---

## 12. Testing architecture

- **Test through the public surface; never widen visibility for tests.** `InternalsVisibleTo` already
  exposes each assembly's internals to its test project, so tests reach internals without `public`
  leaking into production surface.
- **`Aurena.Testing`** is shared test infrastructure: `SyncBus` and `ImmediateDispatcher` make
  bus/dispatch deterministic in tests, and **`EventClassificationAssert`** runs from every test project
  as a build-time guard that fails if any `AppEvent` is unclassified or mis-placed — turning the event
  taxonomy (§7) from a convention into an enforced invariant.
- **Behavioural over implementation.** Tests prefer to confirm that *something happened* by asserting
  on an observable state mutation, rather than verifying that a particular method was called.
  Implementation tests (asserting on mocked dependency calls — e.g. that a repository save or a bus
  publish occurred, or that a guard *prevented* one) are used only when there is no observable state
  change to assert against. The bus's deterministic test doubles (`SyncBus`, `ImmediateDispatcher`)
  exist precisely to make those state changes observable synchronously.
- Each module has a matching test project (`Album.Plugin.Tests`, `Playlists.Plugin.Tests`,
  `RemoteWeb.Plugin.Tests`, `Aurena.Tests`, …), mirroring the module boundaries.

---

## 13. Patterns at a glance

| Pattern | Where | Why |
|---|---|---|
| **Plugin / micro-kernel host** | `PluginManager` + `IPluginRegistration` | Features as isolated, independently-failing units; lean core. |
| **Shared composition root, single container** | `App.axaml.cs` | Plugins both consume and contribute services without sandbox overhead. |
| **Open/closed via `IEnumerable<T>` contributions** | `IEngineContributor`, `IHostedService`, Subsonic integrations | Add a plugin → extend behaviour, zero host edits. |
| **Strategy / composite engine** | `RoutingMediaPlayerEngine` | Per-format playback behind one engine contract. |
| **Repository + Unit of Work** | `IUnitOfWork<TContext>` | Explicit transaction boundaries; repositories stage, owner commits once. |
| **Database-per-module on one file** | `AurenaSqliteOptions` + per-context history tables | Module isolation without distributed-data complexity. |
| **Mediator / in-process pub-sub** | `MemoryMessageBus` | Decouples modules; serial per-subscriber dispatch removes most locking. |
| **Domain vs integration events (enforced)** | `Events/`, `Events/Integration/`, `EventClassificationAssert` | Keeps `internal` boundaries meaningful and cross-module contracts explicit. |
| **Reconcile-over-outbox** | `ReconciliationProcessor` + retry queue | Eventual consistency without durable messaging machinery. |
| **VM→View via DataTemplates** | `DataTemplates` registry | Plugins own their UI; host never names plugin view types. |
| **Source-generated typed IDs** | `PrefixedGuidIdSourceGenerator` | Compile-time safety, no runtime cost. |

---

## 14. Adding a new feature plugin (the worked path)

1. Create a `Plugins/MyFeature.Plugin` library referencing `Aurena.Core`, `Aurena.Infrastructure`,
   `Aurena.UI` with `Private="false"`.
2. If it stores data: add a `MyFeatureContext : DbContext`, route it through
   `UseAurenaSqlite("__MyFeatureMigrationsHistory")`, register `AddUnitOfWork<MyFeatureContext>()` and
   its repositories (scoped, staging-only), and generate a migration.
3. Add an `IPluginRegistration`: register your services in `RegisterServices`, map your VMs→views in
   `RegisterDataTemplates`.
4. Surface it in the UI by registering a `MediaPluginViewModel` subclass (icon, name, search/sort
   capability).
5. If it plays audio: contribute an `IEngineContributor` for your extensions.
6. Communicate with the rest of the app only through `Aurena.Core` contracts and bus events — keep your
   events `internal` (`IDomainEvent`) unless another assembly genuinely consumes them, in which case
   promote an immutable `IIntegrationEvent` into `Aurena.Core/Events/Integration/`.
7. Add a `MyFeature.Plugin.Tests` project; the event-classification assert will run automatically.

The whole point of the architecture is that steps 1–7 require **no changes to the host or any other
plugin** — the seams (`IPluginRegistration`, `IEnumerable<T>` contributions, the bus, the shared
contracts) absorb the new module.
