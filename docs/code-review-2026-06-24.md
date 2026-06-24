# Aurena — Full Code Review (2026-06-24)

## Overall verdict

This is a genuinely well-architected codebase. The microkernel/plugin design is coherent and
consistently applied, the event model is disciplined and build-enforced, and the hard parts (the
audio routing engine, the message-bus concurrency contract) are reasoned about carefully and
documented inline. No systemic problems and no high-severity bugs were found. The weaknesses are
localized and mostly already tracked in the 2026-06-21 cold-review backlog.

Scope of this pass: build, architecture/reference graph, event classification, concurrency patterns,
god-class profiling, and anti-pattern scans. The full 819-test suite was not re-run (slow); the build
is clean apart from the warnings listed at the end.

---

## 1. Architecture & patterns — correct?

Patterns in use, all implemented properly:

- **Microkernel / plugin host** — host + plugins share one DI container; plugins are build-only
  ProjectReferences loaded by the host. Clean.
- **In-process pub/sub message bus** (`IMemoryMessageBus`) as the decoupling backbone, with a
  load-bearing per-subscriber serial-dispatch invariant that's documented (`docs/message-bus.md`).
  Verified the rule is honoured: every stateful mutation handler in `PlaylistMediaLibrary` and
  `AlbumMediaLibrary` is registered via `SubscribeAsync` and runs inline — the one `Task.Run`
  (`PlaylistMediaLibrary.cs:69`) is the explicitly-sanctioned startup backfill on a different table.
  No handler offloads its work.
- **Repository + Unit-of-Work** with per-plugin EF Core contexts on one SQLite file; write methods
  stage, the scope owner commits.
- **Domain/Integration event split** is real and enforced (`EventClassificationAssert`), and
  orthogonally the `IAppCommand` marker.
- **Strategy / contributor** pattern for engines (`IEngineContributor` -> `RoutingMediaPlayerEngine`
  builds an extension->factory map).

The audio engine (`RoutingMediaPlayerEngine`) is the highest-risk code in the solution and the
best-commented: tricky concurrent code (timer-driven crossfade thresholds, engine swaps, seek-settle
windows) handled with a single lock, clearly-scoped critical sections, and clear explanations of why
each guard exists.

---

## 2. Separation / cross-contamination

Clean. Concretely verified:

- **No plugin references another plugin** — zero plugin-to-plugin ProjectReferences. All cross-plugin
  communication goes through Core integration events or Core abstractions.
- **Reference graph is acyclic and layered correctly**: Core -> (nothing but codegen);
  Infrastructure/Audio/UI -> Core; plugins -> Core + UI + abstractions; host -> everything.
- **Event classification holds up.** Traced a sample of integration events to their producers/consumers
  and each has a genuine cross-assembly pair (e.g. `DummyPlaybackChangedEvent`: Aurena.Audio ->
  Aurena.UI; `ShellActionRequestedEvent`: Aurena.UI -> Jukebox.Plugin). None are misclassified domain
  events masquerading as integration.

Forward-looking note (not a defect): every plugin references `Aurena.UI`. Correct today because
plugins carry their own ViewModels/Views. It's also the exact coupling the headless-client/server
vision and `Aurena.Plugins.Abstractions` extraction are meant to dissolve — a known, deliberate,
in-progress direction rather than a smell.

---

## 3. God classes

The previous #1 (`AlbumMediaLibrary`, 802->489 lines) has been substantially decomposed. From a fresh
profile of the largest owned files, no true god class remains. The big files are big for legitimate
reasons:

- `LinuxDiscService` (895) — native libdiscid/cdparanoia interop; long but single-purpose.
- `RetroPcmProvider` (728) / `GStreamerPcmBridge` (638) — DSP/native bridges; 32 fields is data, not
  responsibilities.
- `JukeboxService` (566, 26 methods) — borderline but cohesive: owns one thing (the jukebox queue +
  engine handshake) and already delegated persistence to `JukeboxQueuePersister`. Leave it.
- `PlaylistsEditorViewModel` (667) / `PlayerTransportViewModel` (628) — large MVVM view-models; size
  is inherent to the surface they bind. Not a refactor priority.

---

## 4. Events in the wrong place

None found. The `Events/Integration/` folder in Core contains only types with real cross-assembly
subscribers; plugin-internal events stay internal in each plugin's `Events/` folder. The classification
discipline is working.

---

## 5. Bugs, errors & smells (concrete, fresh findings)

Ordered by what's actually worth acting on:

**a. `RemoteWebService` single-file path bug (latent, ties to the macOS bundling goal).**
`RemoteWebService.cs:199` resolves the web UI via
`Path.GetDirectoryName(Assembly.Location) ?? AppContext.BaseDirectory`. In a single-file publish,
`Assembly.Location` returns "" (empty string, not null), so `GetDirectoryName("")` returns "", the
`?? AppContext.BaseDirectory` fallback never fires, and `wwwrootPath` becomes a relative path that
`Directory.Exists` resolves against the CWD — the remote web UI silently serves nothing. Today's
self-contained DMG is fine only if `PublishSingleFile` is off (which is what the IL3000 warning is
telling you). If single-file is ever enabled, this breaks with no error.
Fix: `string.IsNullOrEmpty(dir) ? AppContext.BaseDirectory : dir`.

**b. `X509Certificate2` obsolete constructor.** `RemoteWebService.cs:108` uses
`new X509Certificate2(path, password)` — SYSLIB0057, obsolete since .NET 9. Migrate to
`X509CertificateLoader.LoadPkcs12FromFile(...)`. Real, low effort.

**c. Fire-and-forget over a synchronous `Subscribe` that wraps async work.**
`RetroTrackListViewModel.cs:63`:
`Subscribe<RetroSettingsChangedEvent>(e => { _ = ReloadOpenCollectionForFilterAsync(); })`. The handler
returns immediately, so the bus's serial-dispatch guard does not cover the reload. It's a read-path VM
reload (probably harmless), but it's exactly the shape the bus rules warn against — worth confirming it
shares no mutable state with the VM's other handlers, and if safe, a one-line comment saying so.

**d. `SegmentPlaybackController.cs:113` CS8629** — `_pendingSeekOffset.Value` after a
`hasPendingSeekForSegment` check the compiler can't correlate. Not a real null risk; cosmetic. Resolve
with a pattern (`is { } offset`) to clear the warning.

**e. Duplicate `using` — `JukeboxFairnessPolicyTests.cs:1-2`** (CS0105). Trivial, delete the dupe.

---

## 6. Outstanding from the existing backlog still open

- **Subsonic endpoint/auth tests** (backlog #3) — confirmed still a gap. `Subsonic.Plugin` has 9
  endpoint classes + `SubsonicAuth`, but tests are only EventClassification + Serialization. Highest-value
  coverage gap and a public-facing API.
- The CS0108 InitializeComponent hides (Avalonia-generated) and the IL2026/IL3050 trimming flood remain
  benign as long as trimming stays off.

---

## Recommended next step

The codebase doesn't need work — it's in good shape. If spending effort, ranked order:
(a) the single-file path fallback in `RemoteWebService` (a real trap directly under the active bundling
goal), then (b) the Subsonic endpoint tests, then the trivial warning cleanups (c-e). Everything else is
fine as-is.
