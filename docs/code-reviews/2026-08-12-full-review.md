# Aurena — Code Review Report

**Date:** 2026-08-12
**Reviewer:** Claude (Opus 4.8), at Damien's request
**Scope:** First-party code (~123k LOC across the app, Core, Audio, UI, Infrastructure, Workflow,
and 10 plugins). Vendored code (Avalonia IconPacks, NostalgicPlayer forks, ASAP/AY agents) excluded.
Concurrency-critical and largest files read in full; structural scans run across the whole first-party
surface. This is a high-confidence sample plus targeted verification, not an exhaustive per-line audit.
**Focus areas requested:** concurrency correctness / timing bugs, god classes, swallowed-but-unlogged
errors, magic numbers, general cleanliness/maintainability.

## Overall verdict

This is **unusually high-quality code.** The concurrency model is deliberate, documented, and
consistent; error handling is disciplined (nearly every swallow carries a justifying comment); naming
is clear; magic numbers are largely already extracted into named constants. The message bus,
`WriteGatedCache`, and `AudioPlayService` in particular read like reference implementations. The
findings below are refinements, not rescues.

---

## 1. Concurrency & timing

Architecture is built on a strong, explicit invariant: **per-subscriber serial lanes**
(`MemoryMessageBus`), **carried identity** instead of reconstruction, and **immutable snapshots** on
the bus. `MemoryMessageBus.SerialDispatcher` correctly flips its idle flag under the *same* lock as the
emptiness check (no stranded-work race); `WriteGatedCache` correctly double-checks under the gate with
a lock-free volatile read path. No correctness bug found in these core pieces.

### 1.1 `PlayingTrackCollection` visibility asymmetry (Low, but concrete — arm64-relevant)
`Aurena.Audio/AudioPlayService.cs`

The class is explicit that `_playingTrack` / `_playingTrackIndex` are `volatile` *specifically because*
UI-thread getters read them off the serial lane (`PlayingTrackIndex`, `CanSkipPrevious`). But
`PlayingTrackCollection` (line 187) is a plain `{ get; private set; }`, written **only on the lane** yet
read on those same cross-thread paths:

```
CanSkipPrevious → CurrentCursor → OrderedTracks → PlayingTrackCollection   (UI thread)
GetTrackFromIndex(index) → PlayingTrackCollection                          (UI thread)
```

Reference read/writes are atomic in .NET, but **visibility/ordering is not guaranteed without a
barrier.** On x86 this is a non-issue; **on Apple Silicon (arm64, weaker memory model) a UI-thread
reader can observe a stale reference** — e.g. `CanSkipPrevious` briefly wrong, or `OrderedTracks`
reading an old snapshot while `_playingTrackIndex` reads the new. One-frame cosmetic glitch at worst,
but a real inconsistency with the file's *own* stated discipline.
**Fix:** make `PlayingTrackCollection`'s backing field `volatile` (via an explicit field), or route the
consistency-sensitive reads through the lane.

### 1.2 Sync-over-async spots (reviewed — acceptable)
- `WriteGatedCache.Get()` uses `Task.Run(LoadInScopeAsync).GetAwaiter().GetResult()` — **correctly**
  offloaded to the pool to avoid a captured-context deadlock, documented as a deliberate legacy read
  path that fires at most once. Fine.
- `TeeStream` sync `Write`/`Flush` overrides bridge to async — the standard unavoidable `Stream`
  adapter shape. Fine.

### 1.3 `RetroPcmProvider` manual threading (reviewed — sound)
The hand-rolled render thread with the `_renderEpoch` generation guard against a timed-out `Join` is
subtle but **correctly reasoned** — the stale-epoch check prevents two render threads driving one agent.
The riskiest concurrency in the codebase, and it holds up. Reflection into `workingPositionSubSong` is
the known version-match trap (already tracked in memory).

---

## 2. Swallowed / unlogged errors

Error handling is **the strongest part of this codebase.** Of ~40 empty/short catch blocks, essentially
all are `OperationCanceledException` (idiomatic) or carry an explicit justifying comment
(`FileUtilities` probe-file cleanup, `StartupBootstrap.TryDeleteBootstrapLog` best-effort). No pattern
of careless swallowing.

### 2.1 Unobserved fire-and-forget faults — helper exists but applied inconsistently (Medium)

The right tool already exists: `Aurena.UI/Common/FireAndForget.cs` — `FireAndForget.Run(work, logger)`
logs any fault so it can't vanish as an unobserved-task exception. Used correctly in `TrackListViewModel`
and `WorkflowsHubViewModel.ApplyRetentionAsync`. But several `_ = XAsync()` sites bypass it and their
target has **no internal try/catch**, so a fault is silently lost:

| Site | Risk |
|---|---|
| `WorkflowsHubViewModel.cs:330` `_ = _engine.DeleteAsync(evicted.Id)` | DB delete; **same class uses the helper elsewhere** — clear oversight |
| `MergeAlbumAction` / `FixDurationsAction` / `AnalyseLoudnessAction` — `Execute() ⇒ _ = RunAsync(album)` | `RunAsync` has **no try/catch** (confirmed: 0 try / 0 catch in all three); a repo/dialog throw faults an untracked task |

Contrast `ScanHubViewModel.PersistPoolSettingsAsync`, which **correctly** wraps itself in try/catch and
documents the best-effort intent. Fix is mechanical: route these through `FireAndForget.Run(...)` (or
give the `RunAsync` bodies a top-level try/catch). Commit `294eee90` already did exactly this for three
`Task.Run` sites — this is an in-progress cleanup worth finishing. Pure-UI-animation fire-and-forgets
(`SlideIn`, `SlideOut`, `Accordion`, `ArtworkFlash`, `FadeSwitch`) are benign and don't need it.

---

## 3. God classes

No true god class (nothing mixing unrelated domains). Three cohesion-stretching candidates:

### 3.1 `SkinService` — 1,014 lines, ~50 methods (worth splitting)
`Aurena.App/Skins/SkinService.cs` carries **three separable responsibilities**:
1. **Discovery/lifecycle** — `RefreshAvailableSkins`, `ResetBundledSkins`, `ResolveSkin`, font registration.
2. **Live-reload file watching** — `StartWatching`/`StopWatching`/`OnSkinsFolderChanged`/`ReloadFromDisk`
   + the `FileSystemWatcher` + theme-variant watch.
3. **The apply pipeline** — `ApplyColourLayer`, `ApplySurfaceColours`, `ApplyFont`, `ApplyFontSizes`,
   `ApplySurfaceImages`, `ApplyBorder`, geometry/value resources, plus `RestoreUntouched` bookkeeping
   over ~7 tracking `HashSet`s.

Extracting a `SkinWatcher` (2) and a `SkinApplier` (3) would leave `SkinService` a thin coordinator and
make the 7 parallel tracking sets — the part most prone to a "forgot to restore key X" bug — testable in
isolation. **Highest-value structural refactor in the report.**

### 3.2 `ScanHubViewModel` (791) & `PlaylistsEditorViewModel` (722)
Large but VMs legitimately aggregate. `ScanHubViewModel` mixes pool selection, per-pool persistence, and
scan orchestration — worth a look for shedding. Not urgent.

### 3.3 `RetroPcmProvider` (782)
Two rendering code paths (BufferDirect vs mixer) behind nullable-field pairs. Splitting into two
strategies behind `IPcmSampleProvider` would remove the nullable-everywhere shape, but the threading is
shared and tightly coupled — a judgement call, not a clear win.

---

## 4. Magic numbers

Largely a non-issue — the codebase already favours named constants (`WorkflowsSettings.MinimumRecent/
MaximumRecent`, `IChannel.MaxNumberOfChannels`, `TicksPerChunk`) and documented default parameters. A
few unexplained literals:

- `RetroPcmProvider.cs:25` `MaxBufferedChunks = 80` — named, but **no comment on why 80** (latency vs
  memory trade-off). One line of rationale would help.
- `RetroPcmProvider` ctor defaults `sampleRate = 44100`, `stereoSeparation = 100` — conventional; `44100`
  recurs, so a shared `AudioDefaults.SampleRate` would centralise it.
- `StartupBootstrap.cs:165` `RetainedFileCountLimit` default `7` — self-evident (a week), acceptable.

No pervasive magic-number problem.

---

## 5. Code quality & maintainability

**Strengths (genuinely notable):**
- Comments explain *why*, not *what* — especially the concurrency rationale on the bus and
  `AudioPlayService`. This is the difference between code that survives a future (incl. AI-authored)
  regression and code that doesn't.
- Visibility discipline (`internal`-by-default) is followed and each `public` names its consumer.
- Immutability on bus payloads is enforced by analyzer, not convention.

**Minor cleanups:**
- `AudioPlayService.LogIndexTransition` is a valuable safety-net trace firing on every advance at Debug —
  fine as-is; just confirm Debug logging is off in Release audio paths (it is high-frequency).
- The `FireAndForget` helper's usefulness argues for making it the *only* sanctioned fire-and-forget path
  and adding an analyzer/grep-gate flagging raw `_ = …Async(` outside UI-animation code — that would
  prevent §2.1 from recurring.

---

## Prioritised recommendations

1. **(Medium) Finish the fire-and-forget cleanup** — route the ~4 real-I/O `_ = XAsync()` sites through
   `FireAndForget.Run`; start with `WorkflowsHubViewModel:330`. Cheap, closes a silent-failure class
   already half-fixed.
2. **(Low–Med, arm64-relevant) Make `PlayingTrackCollection` volatile** to match the discipline already
   applied to `_playingTrackIndex`.
3. **(Refactor) Split `SkinService`** into watcher + applier + coordinator; the one file where size is
   actively hiding the tracking-set bookkeeping.
4. **(Nice-to-have) Document `MaxBufferedChunks = 80`** and centralise the `44100` sample-rate default.

Items 1 and 2 are small, self-contained, and can be done red-first (a failing test for the swallowed
`DeleteAsync` fault, then the fix).