# Aurena — Component & Dependency Diagrams

Supplemental diagrams for [`../CODEBASE_KNOWLEDGE.md`](../CODEBASE_KNOWLEDGE.md).

---

## 1. Assembly dependency direction

The host loads plugins **reflectively at runtime** (`ReferenceOutputAssembly="false"`) — there is *no*
compile-time link from host to plugin. Arrows below are **compile-time references**; the dashed arrow is the
runtime-only load.

```mermaid
graph TD
    Host["Aurena (host / composition root)"]

    subgraph Plugins["Plugins/*  (runtime-discovered)"]
      Album["Feature/Album.Plugin"]
      Retro["Feature/RetroFormats.Plugin"]
      Podcast["Feature/Podcast.Plugin"]
      Jukebox["Feature/Jukebox.Plugin"]
      AudioX["Feature/AudioTransformation.Plugin"]
      Playlists["Core/Playlists.Plugin"]
      RemoteWeb["Core/RemoteWeb.Plugin"]
      Subsonic["Core/Subsonic.Plugin"]
      Kiosk["Core/Kiosk.Plugin"]
      Assistant["Core/Assistant.Plugin"]
    end

    Audio["Aurena.Audio"]
    UI["Aurena.UI"]
    Infra["Aurena.Infrastructure"]
    Core["Aurena.Core"]
    Wf["Aurena.Workflow (engine)"]
    WfAbs["Aurena.Workflow.Abstractions"]
    Ext["Aurena.Extensibility (cross-plugin contracts)"]
    CodeGen["Aurena.CodeGeneration (analyzer only)"]

    Host -. "LoadFrom at runtime" .-> Plugins

    Host --> Audio
    Host --> UI
    Host --> Infra
    Host --> Wf

    Plugins --> UI
    Plugins --> Infra
    Plugins --> WfAbs
    Plugins --> Ext
    Jukebox --> RemoteAbs["Aurena.Remote.Abstractions"]

    Audio --> Core
    UI --> Core
    Infra --> Core
    Wf --> Infra
    Wf --> WfAbs
    WfAbs --> Core
    Ext --> Core
    CodeGen -. "source-generates TypedIds into" .-> Core
```

Key facts:
- `Aurena.UI` and `Aurena.Infrastructure` are **siblings**, both pointing straight at `Aurena.Core`. UI does
  **not** reference Infrastructure — UI building blocks see only Core contracts, never EF/repos/bus impl.
- `Aurena.Core` is the sink: everything points at it; it points at nothing application-specific.
- **Plugins never reference each other.** Shared vocabulary sinks into `Aurena.Core`; cross-plugin
  *contribution contracts* live in `Aurena.Extensibility` (contracts only, no behaviour).
- Plugins reference the shared libs with `Private="false"` (bind to the host's copies, no duplication).

---

## 2. Startup sequence

```mermaid
sequenceDiagram
    participant Main as Program.Main
    participant App as App.OnFrameworkInitializationCompleted
    participant Orch as StartupOrchestrator.RunAsync
    participant PM as PluginManager
    participant SP as ServiceProvider

    Main->>Main: bootstrap Serilog, culture, macOS DYLD re-exec, X11 backend
    Main->>App: start Avalonia
    App->>App: seed appsettings.json, build IConfiguration
    App->>App: configured Serilog handoff (retire bootstrap.log)
    App->>App: apply theme/resolution, show SplashWindow
    App->>App: AddInfrastructure/Services/AudioEngine/UiServices/ViewModels/Editors
    App->>Orch: RunAsync() (background thread)
    Orch->>PM: ScanAndRegister() — reflectively load each plugin
    PM-->>Orch: plugin services + DataTemplates contributed
    Orch->>SP: collection.BuildServiceProvider()  (single container, pinned on App)
    Orch->>SP: start every IHostedService (DB init, reconciliation, remote, subsonic, index builders, workflow engine)
    Note over Orch,SP: splash is GATED on hosted services (index build shows progress)
    Orch->>SP: eagerly construct media engine (surface GStreamer failure here)
    Orch->>App: ShowMainWindowAsync(), fade out splash
```

---

## 3. Playback routing (strategy/composite engine)

```mermaid
graph LR
    Caller["UI / Assistant / Remote / Jukebox"] --> Router["RoutingMediaPlayerEngine\n(IMediaPlayerEngine)"]
    Router -->|".flac .mp3 .ogg .aac"| AlbumEng["Album engine\n(AlbumEngineContributor)"]
    Router -->|".sid .mod .xm .ay …"| RetroEng["Retro engine\n(RetroMediaPlayerEngineContributor)"]
    AlbumEng --> Bridge
    RetroEng -->|"renders PCM"| Bridge["GStreamerPcmBridge\n44.1kHz / stereo"]
    Bridge --> EQ["10-band EQ\nGStreamerEqualizerController"]
    Bridge --> Spectrum["Spectrum / VU\nGStreamerSpectrumProcessor"]
    Bridge --> Out["Audio output device"]
    Router --> Xfade["CrossfadeOrchestrator\n(preload next + fade)"]
    Bus["IMemoryMessageBus"] --> AutoEq["AutoEqualiserCoordinator\n(genre → EQ curve)"]
    AutoEq --> EQ
```

Every source — album or chiptune — funnels through the **same** PCM bridge, so EQ, metering and crossfade
apply uniformly regardless of the codec.

---

## 4. Message bus dispatch model

```mermaid
graph TD
    Pub["Publisher (any thread)"] -->|"Publish&lt;T&gt; (async, returns immediately)"| BusQ{{"MemoryMessageBus"}}
    Pub -->|"PublishSync&lt;T&gt; (inline, high-freq)"| BusS{{"inline sync handlers"}}
    BusQ --> Q1["Subscriber A — serial FIFO lane"]
    BusQ --> Q2["Subscriber B — serial FIFO lane"]
    Q1 --> HA["handler runs, awaited to completion\nbefore A's next event"]
    Q2 --> HB["independent lane, runs concurrently with A"]
```

- **Per-subscriber serial dispatch**: each subscriber *instance* has its own FIFO lane; its handlers never
  overlap, so a stateful subscriber does read-modify-write **without its own lock**.
- `Publish<T>` returns before handlers run, but work is tracked & serialised on each lane (not
  fire-and-forget).
- `PublishSync<T>` runs sync handlers inline (audio callbacks) — **no ordering guarantee** vs `Publish`.

---

## 5. Workflow engine lifecycle

```mermaid
stateDiagram-v2
    [*] --> Persisted: SubmitAsync (persist-then-run)
    Persisted --> Pending: queued
    Pending --> Running: scheduler admits (slot free + exclusive key clear)
    Running --> Running: node N succeeds → node N+1
    Running --> Retry: node Failed (retryable)
    Retry --> Running: backoff, re-run idempotent Start
    Retry --> Faulted: RetryCeiling hit → RollbackAsync
    Running --> Succeeded: last node Succeeded
    Running --> Faulted: node Faulted/Aborted → RollbackAsync
    Running --> Cancelled: cooperative cancel
    Faulted --> [*]
    Succeeded --> [*]
    Cancelled --> [*]
    note right of Persisted
        Crash before commit = never happened.
        Crash after = WorkflowRecoveryService
        re-queues Pending/Running at boot.
    end note
```
